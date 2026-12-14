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
| `UserProfile` | display name, avatar, onboarding, deprecated target, goal-email opt-in | id equals the user id (Q6) |
| `Goal` | cadence, window (fixed at creation), limit, Reward, celebrated / notified stamps | User-scoped (not household); one per `(user, cadence, windowStart)`; `0 <= reward < limit`; met is computed, never stored (ADR 0015 in the frontend repo) |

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
      SharedKernel/        Entity, AggregateRoot, IDomainEvent, Result, Error, ErrorType, HouseholdCalendar
      Households/          Household, HouseholdMember, HouseholdInvite, Permissions, HouseholdSettings, HouseholdPolicy, IHouseholdRepository, events
      Categories/  Transactions/  Recurring/ (RecurrenceCalculator, DueCalculator, MonthlyRule)  Profiles/  Reports/ (ReportMath)
    BudgetTracker.Application/
      Abstractions/        Behaviors/ (Validation, UnitOfWork), Persistence/ (IUnitOfWork, IReadDb, ConstraintErrors), Authorization/ (HouseholdAccess),
                           Events/ (domain event dispatch), ICurrentUser, Ports (IEmailSender, IHouseholdChangeFeed), Paging, SecureTokens
      Auth/  Profile/  Households/ (+ Invites/)  Categories/  Transactions/  Recurring/  Reports/  Realtime/
        <UseCase>/         <UseCase>Command|Query.cs, <UseCase>Validator.cs, <UseCase>Handler.cs  (one folder per use case,
                           one type per file, namespace = folder, e.g. Transactions/CreateTransaction/)
        *.cs               shared types of the feature at its root: responses, errors, validation and access helpers
      DependencyInjection.cs
    BudgetTracker.Infrastructure/
      Persistence/         AppDbContext (IUnitOfWork + IReadDb), Configurations/, Migrations/, Repositories.cs, DesignTimeDbContextFactory
      Identity/ (Identity, JWT, refresh rotation + reuse detection)  Email/ (file sender)  Idempotency/  Realtime/ (in-process change feed)
      Recurring/           OccurrencePoster (the two raw ON CONFLICT writes), RecurringReconcileWorker (hourly BackgroundService)
      DependencyInjection.cs
    BudgetTracker.Api/
      Program.cs
      Http/                ProblemCodes, DataErrorMap, ErrorResults, ApiExceptionHandler, ApiSetup (bearer, rate limits, OpenAPI), CurrentUser
      Controllers/         ApiControllerBase + Auth, Profile, Households (+ Invites), Categories, Transactions, Recurring, Reports, Events (SSE)
      Filters/             HouseholdMemberFilter (global, every {householdId} route), Idempotent (resource filter)
  tests/
    BudgetTracker.UnitTests/           Domain/  Application/  Api/ (incl. ErrorRegistryTests)  Architecture/
    BudgetTracker.IntegrationTests/    Infrastructure/ (TestHost, ApiFactory, TestUsers)  Platform/  Features/  Isolation/  Auth/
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
- **Tokens.** Access JWT 15 min (`sub`, `email`, `jti`). Refresh: 256-bit random, stored as SHA-256 with `family_id`, `expires_at`, absolute cap, `replaced_by`, `revoked_at`; reuse revokes the family. Google sign-in: the Google handler (code + PKCE) hands its ticket to `ExternalSignInCommand`, never to a cookie; the callback redirects with a one-time code (in memory, hashed, 60 s, single use) that `POST /v1/auth/exchange` trades for tokens. Redirect targets are checked against `RedirectAllowList`.
- **Concurrency.** `transactions.version` is an EF concurrency token; the client's `version` is compared explicitly; mismatch is 409 `transaction.stale-version`.
- **Recurring.** `IRecurringReconciler.ReconcileHouseholdAsync(householdId)` computes "today" from the household's IANA zone via `TimeProvider`, runs the Due math with unbounded catch-up, and hands each Due occurrence to `IOccurrencePoster`, which posts it in its own transaction: raw `INSERT ... ON CONFLICT DO NOTHING RETURNING` for the transaction (else `SELECT` the winner), then the same for the confirmed occurrence; if the occurrence already exists for another transaction (skipped or undone meanwhile) it rolls back. The worker sweeps hourly under `pg_try_advisory_lock`, a fresh DI scope per household (failures isolated and logged), as the system (`createdBy = null`). Template create/update raise `RecurringScheduleChanged`; its consumer reconciles that household right after the commit. Undo, skip and delete are ordinary EF commands in one transaction.
- **Realtime.** `AppDbContext` records which households a save touched (`ChangeCollector`) and publishes `HouseholdChanged` hints to the in-process `IHouseholdChangeFeed` only after the commit; the reconciler publishes its own. The Events controller streams them as SSE (`ready`, `household.changed`, `heartbeat`).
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
    Api/            DataErrorMap, ErrorResults, ErrorRegistryTests (every error code is in endpoints.md section 11 under its status)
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

- **Logging.** Serilog via `AddApiLogging` / `UseApiRequestLogging`. Levels in the `Serilog` section (Microsoft and System at Warning). Sinks: console text, and when `LogFiles:Enabled` rolling compact-JSON files (roll at midnight or at `FileSizeLimitMB`; delete beyond `RetainedDays` or `RetainedFileCount`, so disk use is capped). Both sinks sit behind `RepeatSuppressingSink`: at Warning and above, an event identical in source, template, exception type and level is written once per `LogRepeats:WindowSeconds` (60) and the rest are reported as one "repeated N more times" line. An empty recurring sweep logs at Debug. Request logs carry method, path, status, duration, trace id and `UserId`; health checks are logged at Verbose. Tests turn files off and raise the level to Warning.

Rules: test first for domain logic and each endpoint's error codes; integration tests use a real Postgres, never the EF in-memory provider; the isolation coverage test makes a missing isolation test a build failure.

## 8. Build order

All phases were done on 2026-12-06, including Google sign-in and Gmail delivery (186 unit, 185 integration tests green).

0. **Skeleton (done).**
1. **Auth + profile + households (done).**
2. **Categories (done).**
3. **Transactions (done):** pagination, idempotency, concurrency.
4. **Recurring (done):** calculators, reconcile, worker, undo/skip/delete.
5. **Reports (done).**
6. **Realtime (done):** SSE over fetch with the bearer token.
