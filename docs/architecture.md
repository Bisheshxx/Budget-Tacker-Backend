# Architecture and layout

Status: **decided.** DDD with CQRS, four projects, .NET 10. (Direction set by the project owner on 2026-11-17; it replaces my earlier single-project vertical-slice proposal.) Phase 0 is scaffolded and green; no feature code yet.

## 1. Shape

```
Api  ───────►  Application  ───────►  Domain
 │                 ▲
 └──► Infrastructure ┘   (Infrastructure implements Application's ports; Api composes everything)
```

| Project | Owns | Depends on |
| --- | --- | --- |
| `BudgetTracker.Domain` | Aggregates, entities, value objects, domain services, domain events, repository interfaces, `Result`/`Error`. **No packages, no references.** | nothing |
| `BudgetTracker.Application` | CQRS: commands, queries, handlers, validators, pipeline behaviors, DTOs, ports (`IUnitOfWork`, `IReadDb`, `IEmailSender`, `ICurrentUser`...). | Domain |
| `BudgetTracker.Infrastructure` | EF Core (`AppDbContext`, configurations, migrations, repositories, `IReadDb`), ASP.NET Identity, JWT and refresh-token services, email, Google, idempotency store, the recurring `BackgroundService`. | Application |
| `BudgetTracker.Api` | MVC controllers (API only, no views), HTTP error mapping, auth wiring, CORS, rate limiting, OpenAPI, health, `Program.cs`. | Application, Infrastructure |

Why four projects: the dependency rule ("the domain knows nothing about EF, HTTP or Identity") is enforced by the compiler, not by convention. The handoff's recurring and permission rules are the real domain here, and they stay unit-testable without a database.

Feature folders are kept **inside** each layer, so navigating by use case still works: `Application/Households/CreateHousehold/{CreateHouseholdCommand,Handler,Validator}.cs`, `Api/Controllers/HouseholdsController.cs`.

## 2. DDD model

**Aggregates** (one is loaded and saved per command; cross-aggregate references are by id only):

| Aggregate root | Contains | Key invariants (also backed by DB constraints) |
| --- | --- | --- |
| `Household` | `HouseholdMember` entities (role, `joinedAt`, `leftAt`), `HouseholdInvite` entities, `HouseholdSettings` and `Permissions` value objects | Exactly one active Admin; one active membership per person; Personal household cannot be left, deleted or invited into; `periodStartDay` 1..28; valid IANA zone; Admin leaving transfers to earliest `joinedAt`; last member out deletes; invite single-use, 7 days, only a hash stored |
| `Category` | name, color, icon, owner household (null = system) | System categories read-only; name unique per household |
| `Transaction` | amount, type, date, note, `createdBy`, `version` | Amount > 0; never moves between households; note defaults to the template's name when posted by a template; version increments on edit |
| `RecurringTransaction` | template, `MonthlyRule` value object | Category required; `monthlyRule` iff monthly; nth-weekday `firstDueDate` derived, never trusted; deactivate-not-delete |
| `RecurringOccurrence` | template id, date, status, transaction id | Unique `(templateId, date)`. Its own aggregate (not a child list on the template) because the set is unbounded |
| `UserProfile` | display name, avatar, onboarding, deprecated target | id equals the user id (Q6) |

`AppUser` (ASP.NET Identity) is an **infrastructure** type; the domain never sees it. Registration is an application command that coordinates Identity and the aggregates in one transaction.

**Domain services** (pure, no I/O, take `DateOnly today`): `RecurrenceCalculator`, `DueCalculator`, `HouseholdPolicy` (the permission matrix: role x toggles x authorship, including "auto-posted entries have no author", Q8). Report math is a pure class in Application (it is a read-side computation).

**Domain events** (`MemberJoined`, `TransactionPosted`, ...): raised by aggregates, dispatched in-process after the unit of work commits. First consumer is the later realtime stream (`household.changed`); not needed before phase 6.

**Errors**: expected failures are **returned** as `Result` / `Result<T>` with an `Error { Code, Detail, Type, Errors? }`, never thrown. `ErrorType` maps to HTTP status in the Api (`ErrorResults`), and the status maps to `DataError`. Exceptions are for bugs and become a 500 `server.error`.

## 3. CQRS

Same database, two models:

- **Commands** (`ICommand<Result>` / `ICommand<Result<T>>`): validate, load the aggregate through its repository, call a domain method, repository `Add`/update. **Handlers do not call `SaveChanges`.** A `UnitOfWorkBehavior` wraps every command in a DB transaction, commits, then dispatches domain events. No command returns an entity; it returns an id or a small DTO.
- **Queries** (`IQuery<Result<T>>`): no aggregates, no tracking. Handlers project straight to response DTOs from `IReadDb` (no-tracking `IQueryable` sets, implemented by `AppDbContext`). Application therefore references the EF Core abstractions package, but not Npgsql.
- **Pipeline** (outermost first): `ValidationBehavior` (FluentValidation, returns `validation.failed` with per-field errors; **built**), then `UnitOfWorkBehavior` (commands only; phase 1). Authorization is not a behavior: handlers call the household policy explicitly, because the rule depends on loaded data (role, toggles, authorship).
- **Mediator**: the source-generated `Mediator` package (MIT). Chosen over MediatR (commercial license) and hand-rolling (we would own the pipeline code). Controllers depend on the `ISender` interface and call `Send(...)`.
- **Convention enforced by a test**: every command and query returns `Result` or `Result<T>` (the validation behavior depends on it).

Idempotency stays an HTTP concern (an endpoint filter storing the response for an `Idempotency-Key`), not a command behavior.

## 4. Layout

```
Budget-tracker-api/
  BudgetTracker.slnx   global.json (SDK 10.0.300, MTP test runner)   Directory.Build.props   Directory.Packages.props
  docker-compose.yml   .editorconfig   .github/workflows/ci.yml   CLAUDE.md   docs/
  src/
    BudgetTracker.Domain/
      SharedKernel/        Entity, AggregateRoot, IDomainEvent, Result, Error, ErrorType        (built)
      Households/          Household, HouseholdMember, HouseholdInvite, Permissions, HouseholdSettings, HouseholdPolicy, IHouseholdRepository, events
      Categories/  Transactions/  Recurring/ (RecurrenceCalculator, DueCalculator, MonthlyRule)  Profiles/
    BudgetTracker.Application/
      Abstractions/        Behaviors/ (ValidationBehavior built; UnitOfWorkBehavior), Persistence/ (IUnitOfWork, IReadDb), ICurrentUser, IEmailSender, ITokenService
      Auth/  Profile/  Households/  Categories/  Transactions/  Recurring/  Reports/
        <UseCase>/         Command|Query, Handler, Validator, Response   (one folder per use case)
      DependencyInjection.cs                                                                     (built)
    BudgetTracker.Infrastructure/
      Persistence/         AppDbContext (built, empty), Configurations/, Migrations/, Repositories/, ReadDb
      Identity/  Tokens/ (JWT, refresh rotation + reuse detection)  Email/  Idempotency/  BackgroundJobs/ (RecurringReconcileWorker)
      DependencyInjection.cs                                                                     (built)
    BudgetTracker.Api/
      Program.cs                                                                                 (built)
      Http/                ProblemCodes, DataErrorMap, ErrorResults, ApiExceptionHandler          (built)
      Controllers/         ApiControllerBase (built) + one controller per port: Auth, Profile, Households, Categories, Transactions, Recurring, Reports
      Filters/             IdempotencyFilter, rate limits (action filters)
  tests/
    BudgetTracker.UnitTests/           Domain/  Application/  Api/  Architecture/
    BudgetTracker.IntegrationTests/    Infrastructure/ (TestHost, ApiFactory)  Platform/  Features/  Isolation/  Recurring/  Auth/  Contract/
```

## 5. Stack

| Concern | Choice |
| --- | --- |
| Runtime | .NET 10 (LTS), C# 14, `.slnx`, central package management, nullable and warnings-as-errors, `latest-recommended` analyzers |
| HTTP | ASP.NET Core controllers (`[ApiController]`, no views) deriving `ApiControllerBase`, attribute routes starting `ApiRoutes.V1`, action filters |
| Data | EF Core 10 + Npgsql, snake_case naming, migrations in Infrastructure. Raw SQL only for the two idempotent recurring writes (`ON CONFLICT DO NOTHING`) |
| Identity | ASP.NET Core Identity (`IdentityUser<Guid>`), `AddJwtBearer`, hand-rolled refresh-token service |
| CQRS | `Mediator` (source generated), FluentValidation |
| OpenAPI | Built-in `Microsoft.AspNetCore.OpenApi`; frontend types generated with `openapi-typescript` |
| Ids | `Guid.CreateVersion7()` |
| Time | `TimeProvider` injected everywhere |
| Tests | xUnit v3 on Microsoft.Testing.Platform (required by the .NET 10 SDK; configured in `global.json`), Testcontainers Postgres |

## 6. Key design points

- **Controllers are thin.** A controller binds the request, sends exactly one command or query, and maps the `Result` with `FromResult(...)`. Business rules never live in a controller. `ApiControllerBase` maps every `ErrorType` to its status with problem+json, and MVC's own binding failures become `validation.failed` (422, per-field `errors`) or `request.malformed` (400, bad JSON). MVC does not combine a `[Route]` on a base class with the derived one, so each controller writes its full route: `[Route(ApiRoutes.V1 + "/households")]`. Request bodies are plain records; real validation is FluentValidation in Application, not DataAnnotations.

- **Actor and authorization.** `ICurrentUser` (Application port, implemented in the Api from the JWT `sub`) is the only way to get a user id. Request/command types never carry one (an architecture test forbids properties named `UserId`/`ProfileId`/`CreatedBy` on commands). A handler resolves the actor's membership, calls `HouseholdPolicy`, and returns `Error.Forbidden` / `Error.NotFound`. Non-members: 403 on household routes, 404 on row routes (endpoints.md).
- **No global EF query filters for tenancy**: they behave like RLS but silently break the worker and migrations. Every query is explicitly scoped by `householdId`; the isolation tests are the safety net.
- **Tokens.** Access JWT 15 min (`sub`, `email`, `jti`). Refresh: 256-bit random, stored as SHA-256 with `family_id`, `expires_at`, absolute cap, `replaced_by`, `revoked_at`; reuse revokes the family. Google callback exchanges a one-time code (hashed, 60 s) for tokens.
- **Concurrency.** `transactions.version` is an EF concurrency token; the client's `version` is compared explicitly; mismatch is 409 `transaction.stale-version`.
- **Recurring.** `ReconcileHouseholdAsync(householdId, today)` posts each Due occurrence in its own transaction using raw `INSERT ... ON CONFLICT DO NOTHING RETURNING` then a `SELECT` of the winner. The worker computes `today` per household from its IANA zone via `TimeProvider`, holds `pg_try_advisory_lock`, isolates failures per household, logs counts, acts as a system actor (`createdBy = null`). Create/update call the same command inline.
- **Registration.** One transaction creates `AspNetUsers`, the `UserProfile`, the Personal `Household` and its Admin membership.
- **Data conventions.** `DateOnly` to `date`; moments are `timestamptz` (UTC); enums as `text` with check constraints; money `integer`. Unique and partial-unique indexes carry the invariants.
- **Config and secrets.** Options pattern with `ValidateOnStart`; user-secrets locally, environment variables in deployment.
- **CORS.** Origin allow-list from config; no `AllowCredentials`. (Built and tested.)

## 7. Tests

```
tests/
  BudgetTracker.UnitTests/                   # no I/O, seconds
    Domain/         Result, AggregateRoot (built); Household invariants, HouseholdPolicy matrix, RecurrenceCalculator, DueCalculator (port of due.test.ts case for case)
    Application/    ValidationBehavior (built); handlers with fake repositories where a DB adds nothing; ReportMath (frontend fixtures)
    Api/            DataErrorMap, ErrorResults (built)
    Architecture/   every command/query returns Result; commands carry no user id; handlers sealed
  BudgetTracker.IntegrationTests/            # real Postgres via Testcontainers
    Infrastructure/ TestHost (one container per run), ApiFactory (FakeTimeProvider, test config)     (built)
    Platform/       health, problem+json, CORS, no cookies, OpenAPI, Scalar, controller base behaviour (built; uses a test-only controller)
    Features/       each endpoint: happy path + every error code in endpoints.md
    Isolation/      "member of A can never read or write B" for every household-scoped route + a coverage test over EndpointDataSource
    Recurring/      10 parallel reconciles, time zones, undo-then-reconcile, template delete, worker sweep isolation
    Auth/           refresh rotation and reuse, no session cookies, email flows with an in-memory IEmailSender
    Contract/       OpenAPI snapshot, error-code registry
```

Rules: test first for domain logic and each endpoint's error codes; integration tests use a real Postgres, never the EF in-memory provider; the isolation coverage test makes a missing isolation test a build failure.

## 8. Build order

0. **Skeleton (done):** solution, four projects, Result/Error/Entity kernel, mediator + validation behavior, problem+json, CORS, health, OpenAPI, Testcontainers fixture, CI. 35 unit and 7 integration tests green. Not yet done from the original phase 0 list: the first EF migration (there are no entities to migrate), and `UnitOfWorkBehavior` (arrives with the first writes).
1. Auth + profile + households (Identity, tokens, Google, email flows, `Household` aggregate and policy, isolation matrix scaffold).
2. Categories.
3. Transactions (pagination, idempotency, concurrency).
4. Recurring (domain calculators first, then reconcile, worker, undo/skip/delete).
5. Reports.
6. Realtime (SSE over fetch with the bearer token).
