# CLAUDE.md

First-party .NET backend for the Budget Tracker app. The frontend lives in the sibling repo `../Budget-tracker` (TanStack Start / React). It used Supabase, which is being dropped completely; the old data was a demo and is not migrated.

## Source of truth (read before changing anything)

1. `../Budget-tracker/docs/backend-handoff.md` is **the contract**. Link to it, never copy it. If it disagrees with the ports, the ports win.
2. Ports: `../Budget-tracker/src/data/**/I*Repository.ts` plus the domain types they import.
3. ADRs `../Budget-tracker/docs/adr/0010` (recurring), `0011` (error contract), `0012` (households), and `../Budget-tracker/CONTEXT.md` (vocabulary: Household, Period, Due, Admin, Contributor...).
4. `../Budget-tracker/supabase/` is **reference only**. Reproduce its rules (constraints, permissions, error semantics); do not keep it.
5. This repo: `docs/endpoints.md` (port to endpoint map), `docs/architecture.md`, `docs/open-questions.md`.

**Contract changes happen in the frontend repo** (ports, handoff, ADRs) in the same change as the API. Do not quietly diverge here; update `docs/endpoints.md` when an endpoint changes.

## Decisions already made (do not re-litigate)

- ASP.NET Core Identity + EF Core + Npgsql. Access JWT (~15 min) plus rotating refresh token with reuse detection (revoke the whole family). Google sign-in through the external login flow, finished by a one-time code exchange.
- **No auth cookies anywhere.** Tokens travel in JSON bodies and the `Authorization` header. CORS is a plain origin allow-list **without credentials**. Never put a token in a URL or a log.
- Recurring auto-posting is **server-owned**: a `BackgroundService` sweeping hourly, per Household time zone, idempotent through unique constraints and `ON CONFLICT DO NOTHING`. The client never triggers it.
- Email confirmation and password reset are **in v1**, behind `IEmailSender` (Gmail SMTP through MailKit with an app password from user-secrets / env vars, Q13; `Email:Sender` picks `smtp`, `file` or `none`; the SMTP connection tolerates only an undetermined certificate revocation status, which macOS often reports; in-memory in tests). Forgot/resend always return 204 (no account enumeration); a reset revokes all refresh tokens.
- Google sign-in uses ASP.NET Core's Google handler but never signs in with it: the ticket goes to `ExternalSignInCommand`, the browser gets a one-time code (in memory, hashed, 60 s), and `POST /v1/auth/exchange` returns tokens. Only the transient correlation cookie (path `/v1/auth/google/callback`) is ever set; no session or auth cookie (tests enforce it). A Google email links to an existing account only if that account's email is confirmed.
- Profile id equals user id (same GUID). Profile currency / Period day are stored on the Personal household and projected through `/v1/profile`.
- Permissions: auto-posted entries have no author (only Admin or the toggles can edit/delete/undo them); template changes follow creator / Admin / toggle; any member may call the reconcile repair endpoint.
- Fresh Postgres database, no data migration. Local Docker Postgres for now; hosting and managed DB are decided later (host must keep one instance always running).
- Money is integer cents. Dates are `DateOnly` / `YYYY-MM-DD`. Moments are UTC. "Today" comes from the Household's IANA zone via an injected `TimeProvider`, never the server clock or `DateTime.Now`.
- **The actor always comes from the token** (`sub`). Ignore any user id in a request body; never define request types with a user id.
- Errors are `application/problem+json` with a stable dotted `code`, mapped to the frontend's `DataError` codes (registry in `docs/endpoints.md` section 11).
- Logging is Serilog (`Http/ApiLogging.cs`): readable console plus rolling JSON files under `logs/` (daily, 10 MB per file, kept 14 days and at most 31 files; `LogFiles` section). One request line per call with the path only, never the query string. Identical warnings/errors within 60 s are written once, then summarised with a count (`RepeatSuppressingSink`, `LogRepeats` section). Code logs through `ILogger<T>` with `[LoggerMessage]`, never the static `Log`.
- **MCP for Claude lives in this API** at `/mcp` (`Api/Mcp/`, official C# SDK, Streamable HTTP, stateless). Tools are thin like controllers: membership through `McpAccess`, one command/query, `McpResults` maps the `Result` to `{ code, message, errors }`. `create_transaction` takes an **optional `idempotencyKey` argument** (Claude cannot send headers; without it, no deduplication), run through `IdempotentExecution`, the same rule the REST `[Idempotent]` filter uses. Every household tool needs a case in `McpIsolationTests`.
- **OAuth 2.1 for MCP clients** (`docs/endpoints.md` section 15): a minimal hand-rolled authorization server (`Application/OAuth`, `OAuthController`), no OpenIddict. Code + PKCE S256 only, dynamic registration, in-memory hashed 60 s codes, tokens from `TokenService` with `aud` = `{App:PublicBaseUrl}/mcp` and a per-client refresh family. The default authorization policy accepts only the API audience, so OAuth tokens cannot call `/v1`; `/mcp` accepts the MCP audience, plus API tokens when `Mcp:AcceptApiTokens` (Development). Deliberate exceptions: `/oauth/*` and `/.well-known/*` live outside `/v1`, and `/oauth/*` errors use the RFC 6749 JSON format. The consent page is the frontend's `/oauth/consent`; the API renders no page and sets no cookie.
- **Goals** (`docs/endpoints.md` section 16, frontend ADR 0015) are **user-scoped**, not household-scoped: no `{householdId}` in the path, always the caller's Personal household, another user's goal is 404. Cadences monthly / half-yearly / yearly (no weekly), windows built from Periods (`GoalWindow`) and stored at creation, one per cadence per window. "Met" is computed live on every read, never stored; the user is trusted (free edits, no cross-goal checks). The dialog's `celebratedAt` and the opt-in email's `notifiedAt` are the only stamps; `GoalCongratulationWorker` sweeps hourly.
- Versioned under `/v1`, camelCase JSON, GUID ids, opaque cursor pagination, `Idempotency-Key` on create endpoints.
- **Architecture: DDD + CQRS, .NET 10, four projects** (`Domain` <- `Application` <- `Infrastructure`, `Api` composes). Domain has no packages or references. Commands and queries go through the source-generated `Mediator`; every one returns `Result` / `Result<T>` (expected failures are returned, never thrown). Details in `docs/architecture.md`.

## Working rules

- **Authorization lives in one place** (`HouseholdAccess` and its endpoint filter). Handlers do not check membership themselves. Every query is explicitly scoped by `householdId`.
- **Every household-scoped endpoint gets a cross-household isolation test** ("a member of A can never read or write B"). `MatrixCoverageTests` fails the build if one is missing.
- **Every endpoint's error codes are tested** and match the registry; the `DataError` status mapping is part of "done".
- Invariants are enforced by database constraints, not only code: one active Admin, one active membership, `(recurring_transaction_id, transaction_date)` and `(recurring_transaction_id, occurrence_date)` unique, `periodStartDay` 1..28.
- Removing a member never deletes their entries: membership is soft-ended (`left_at`), `created_by` is never cascade-deleted.
- `createdBy`, `updatedBy`, `updatedAt`, `version` are server-stamped. A row never moves between households.
- A recurring-linked transaction saved without a note takes the template's name (domain code, for every writer).
- Domain logic is unit-tested without a database; test first for the recurrence/Due math (port `../Budget-tracker/tests/features/recurring/due.test.ts` case for case) and the report math (same fixtures as the frontend). Integration tests use a real Postgres, never the in-memory provider.
- Use raw SQL only for the two idempotent recurring writes (`ON CONFLICT`); everything else is EF.
- No MediatR (commercial) and no AutoMapper. Repositories exist only for aggregates (commands); queries project straight from `IReadDb` with no tracking and never load aggregates. Handlers do not call `SaveChanges`; the unit-of-work behavior commits commands.
- Authorization rules (role x toggles x authorship) live in the domain (`HouseholdPolicy`); handlers call it explicitly. No user id on any command or query; the actor comes from `ICurrentUser`.
- Layout: one folder per use case everywhere: `Application/<Feature>/<UseCase>/` holds `<UseCase>Command|Query.cs`, `<UseCase>Validator.cs` (if it has rules) and `<UseCase>Handler.cs`, one type per file, namespace = folder. Types shared by a feature (responses, errors, validation helpers, access helpers) sit one per file at the feature root (`Application/<Feature>/`); a sub-feature may nest (`Households/Invites/<UseCase>/`); controllers in `Api/Controllers/<Feature>Controller.cs`: `[Route(ApiRoutes.V1 + "/<feature>")]`, derive `ApiControllerBase`, inject `ISender`, one command/query per action, return `FromResult(...)`. API controllers only, no views. Validation lives in FluentValidation, not DataAnnotations.
- Build order: skeleton, then auth + profile + households, categories, transactions, recurring (+ worker), reports, realtime. Do not start a phase before the previous one's tests are green.
- Secrets: never commit them. User-secrets locally, environment variables in deployment.
- Do not commit, push, create databases, or touch the frontend repo unless asked. Before dropping or resetting a database or rewriting a migration that has been applied anywhere, ask.
- Keep this file and `docs/endpoints.md` current. If a decision changes, change it here in the same commit.

## Commands

- `docker compose up -d db`: local Postgres for development.
- `dotnet build` / `dotnet test` (the .NET 10 SDK runs xUnit v3 on Microsoft.Testing.Platform, set in `global.json`). Integration tests start their own Postgres through Testcontainers; Docker must be running.
- `dotnet test --project tests/BudgetTracker.UnitTests`: fast loop for the pure logic (no Docker).
- `dotnet ef migrations add <Name> -p src/BudgetTracker.Infrastructure -s src/BudgetTracker.Api -o Persistence/Migrations` / `dotnet ef database update -p src/BudgetTracker.Infrastructure -s src/BudgetTracker.Api`. Migrations are generated code (analyzers skip them via `.editorconfig`).
- OpenAPI document: `/openapi/v1.json`; the frontend generates its TypeScript types from it.

## Status

All phases (0 to 6) are implemented and green, plus Goals (section 16, 2026-12-12): 248 unit and 268 integration tests. Every endpoint in `docs/endpoints.md` exists, including Google sign-in and Gmail delivery, plus the MCP endpoint and its OAuth server (`docs/endpoints.md` sections 14 and 15); both read their secrets from user-secrets (keys listed in `docs/TODO.md`). The `InitialSchema`, `AddOAuth` and `AddGoals` migrations are applied to the local dev database. The frontend's part of Goals is in `docs/frontend-goals.md`. Next steps are in `docs/TODO.md`.
