# TODO

Last updated 2026-11-29. Phase 0 is done (37 unit, 22 integration tests at the time). Phase 1 is **started, not finished**: the household domain and its command handlers exist (117 unit tests in total), but there is no persistence, auth, or HTTP endpoint yet. The OpenAPI document still has `paths: {}`.

## Pick up here

1. **Start Docker Desktop.** The local database is now on port **5433** (remapped 2026-11-29 because another container holds 5432; see `docker-compose.yml` and `src/BudgetTracker.Api/appsettings.Development.json`). Integration tests use Testcontainers and also need Docker.
2. **Next slice (needs Docker):** `IReadDb`, `UnitOfWorkBehavior`, EF configurations + first migration (Identity, `user_profiles`, `households`, `household_members`, `household_invites`), the `IHouseholdRepository` implementation, a real `ICurrentUser`, then the `HouseholdsController` with its isolation tests.
3. **Alternative (no Docker):** auth domain and handlers against fakes (register, token service, refresh rotation + reuse detection).
4. To run the API: `docker compose up -d db`, then `dotnet run --project src/BudgetTracker.Api --launch-profile http`. Scalar is at http://localhost:5222/scalar (empty until a controller exists; `/health/*` is not in OpenAPI).

## Phase 1: auth, profile, households (in progress)

Do the domain first, test first.

Done (domain and handlers, unit-tested with fakes, no database):

- [x] `Household` aggregate in Domain: members, invites, `HouseholdSettings`, `Permissions`; invariants (one active Admin, one active membership, Personal household rules, Admin leave transfers to earliest `joinedAt`, last member out). 2026-11-29.
- [x] `HouseholdPolicy` permission matrix (role x toggles x authorship; auto-posted entries have no author, Q8). 2026-11-29.
- [x] Ports: `IHouseholdRepository` (Domain), `ICurrentUser`, `IUnitOfWork` (Application; interfaces only, no implementations).
- [x] Command handlers + validators: create household, update settings, remove member, transfer admin, leave. Tested with a fake repository.

Not done:

- [ ] Ports still missing: `IReadDb` (adds the EF Core abstractions package to Application), `IEmailSender`, `ITokenService`.
- [ ] Invite handlers: create, list pending, revoke, preview, accept (the aggregate methods exist; no handlers).
- [ ] Household queries: list households, list people.
- [ ] `UnitOfWorkBehavior` (commands only: transaction, commit, dispatch domain events).
- [ ] First EF migration: Identity tables, `user_profiles`, `households`, `household_members`, `household_invites`, with the partial unique indexes. Add `dotnet ef` tooling if missing. Repository implementation and a real `ICurrentUser` (from `sub`).
- [ ] Registration command: user + profile + Personal household + Admin membership in one transaction; sends the confirmation email.
- [ ] Auth controllers: register, confirm-email, resend-confirmation, login, refresh (rotation + reuse detection), logout, session, forgot-password, reset-password.
- [ ] Google sign-in: start, callback (transient correlation cookies only, scoped to `/v1/auth/google`), exchange.
- [ ] JWT bearer wiring and a Bearer scheme in the OpenAPI document so Scalar shows an Authorize box.
- [ ] Rate limiting on `/auth/*` (429 with `Retry-After`).
- [ ] Profile controller (`GET`/`PATCH /v1/profile`, currency and Period day stored on the Personal household).
- [ ] Households controller: list, create, settings, people, remove member, transfer admin, leave, invites (list, create, revoke, preview, accept).
- [ ] Isolation test scaffold: the matrix test and the coverage test over `EndpointDataSource`.
- [ ] Test: no response ever sets a session cookie.
- [ ] Idempotency-Key action filter and its table (needed by the first create endpoint).
- [ ] Docs: add `instance` (request path, no query string) to the error shape in `docs/endpoints.md` section 1 (implemented 2026-11-29 in `Program.cs`, not yet documented).
## Later phases (from `docs/architecture.md`)

- [ ] Phase 2: categories.
- [ ] Phase 3: transactions (cursor pagination, idempotency, `version` concurrency).
- [ ] Phase 4: recurring (port `../Budget-tracker/tests/features/recurring/due.test.ts` first, then reconcile, hourly worker with advisory lock, undo, skip, delete).
- [ ] Phase 5: reports (port `report-compute.util.ts`, reuse the frontend fixtures).
- [ ] Phase 6: realtime over SSE with the bearer token (fetch streaming).

## Open or pending decisions

- [ ] **Q13:** email provider, sender domain and frontend base URL for confirm and reset links. Does not block phase 1 (log and in-memory senders).
- [ ] **Q1:** hosting (the host must keep one instance always running).
- [ ] **Q2:** managed Postgres, chosen with the host.
- [ ] Scalar: using 2.21.0; decide whether to move to 3.0.0.
- [ ] Optional: `git init` and a remote for `Budget-tracker-api` (it is not a git repository yet).

## Frontend repo follow-ups (nothing touched yet; do only when asked)

- [ ] Write the new ADR ("first-party .NET backend with ASP.NET Core Identity") and update ADR 0012's Status, as the handoff asks (the database decision is now made: local now, managed later).
- [ ] Port changes listed in `docs/endpoints.md` section 10: drop caller-supplied `userId`, opaque cursors with `{ items, nextCursor }`, `version` on `TransactionUpdate`, drop `createForRecurringOccurrence` and `recordConfirmed`, split `recordSkipped` into undo and skip-upcoming, new auth methods and screens for email confirm and password reset, hide Undo for Contributors without the delete toggle.
- [ ] Pick the OpenAPI to TypeScript generator (`openapi-typescript`), add a contract test in CI, then write `createApiDataSource()`.

## Housekeeping

- [x] No API server is left running (stopped 2026-11-29).
- [ ] Docker was not running on 2026-11-29, so the 22 integration tests failed to start (Testcontainers). Run `dotnet test` with Docker up to confirm they are green, including the new `instance` assertion in `ControllerTests`.
- [ ] `docs/open-questions.md` still contains the original question list below the answered table; trim it once Q13 is settled.
