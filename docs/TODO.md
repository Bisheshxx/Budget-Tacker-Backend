# TODO

Last updated 2026-12-06. **Every endpoint in `docs/endpoints.md` is implemented and tested** (186 unit, 166 integration tests green), except the parts that need third-party credentials: Google sign-in and real email sending.

## Pick up here

1. **Apply the first migration to the local dev database** (not done: it changes your database, so it waits for you). With Docker up: `docker compose up -d db`, then
   `dotnet ef database update -p src/BudgetTracker.Infrastructure -s src/BudgetTracker.Api`.
   The migration is `InitialSchema` in `src/BudgetTracker.Infrastructure/Persistence/Migrations/`; it was never applied anywhere except throwaway test containers, so it can still be regenerated freely.
2. Run the API: `dotnet run --project src/BudgetTracker.Api --launch-profile http`. Scalar at http://localhost:5222/scalar. In Development, with no `Jwt:SigningKey` set, tokens are signed with a random per-process key (sessions end on restart); set one with `dotnet user-secrets set Jwt:SigningKey <32+ chars> --project src/BudgetTracker.Api` to keep them. Emails (confirm, reset) are written as `.txt` files (path is logged); open the link from there.
3. Frontend: the contract changes in `docs/endpoints.md` section 10 (items 1 to 11), then generate types from `/openapi/v1.json` and write the API data source.

## Needs third-party setup (deferred by decision, 2026-12-06)

Local secrets go in user-secrets (stored in `~/.microsoft/usersecrets/<UserSecretsId>/secrets.json`, outside the repo; the API project has a `UserSecretsId`). Run each once from the repo root; check with `dotnet user-secrets list --project src/BudgetTracker.Api`. In production the same keys are environment variables, with `__` for `:` (e.g. `Email__Smtp__Password`).

```
# Gmail (account with 2-Step Verification; app password from https://myaccount.google.com/apppasswords)
dotnet user-secrets set "Email:Smtp:Username" "<gmail address>"        --project src/BudgetTracker.Api
dotnet user-secrets set "Email:Smtp:Password" "<16-char app password>" --project src/BudgetTracker.Api
dotnet user-secrets set "Email:FromAddress"   "<gmail address>"        --project src/BudgetTracker.Api
dotnet user-secrets set "Email:FromName"      "Budget Tracker"         --project src/BudgetTracker.Api

# Google sign-in (OAuth client, Web application, redirect URI http://localhost:5222/v1/auth/google/callback)
dotnet user-secrets set "Authentication:Google:ClientId"     "<client id>"     --project src/BudgetTracker.Api
dotnet user-secrets set "Authentication:Google:ClientSecret" "<client secret>" --project src/BudgetTracker.Api

# Optional: keep sign-ins across API restarts (otherwise a random key per run)
dotnet user-secrets set "Jwt:SigningKey" "<any random string, 32+ characters>" --project src/BudgetTracker.Api
```

The key names are what the code will read once the Gmail sender and Google sign-in are built.

- [ ] **Gmail SMTP sender** (Q13): sending address, app password in user-secrets / environment, production `App:FrontendBaseUrl`. Implement `IEmailSender` with SMTP and select it with `Email:Sender`.
- [ ] **Google sign-in**: OAuth client id and secret; then `GET /v1/auth/google/start`, `/callback` (transient correlation cookies scoped to `/v1/auth/google` only), `POST /v1/auth/exchange` (one-time code, 60 s, hashed), the `redirectTo` allow-list, and the "no cookies except the correlation ones" test.

## Known limits and follow-ups

- [ ] Realtime: membership is checked when a stream opens, not continuously; a removed member keeps receiving hints (no data) until they reconnect. Consider closing streams on membership change or token expiry.
- [ ] Realtime feed is in-process: fine for one instance (the hosting decision); several instances need Postgres `LISTEN/NOTIFY` behind `IHouseholdChangeFeed`.
- [ ] Identity checks emailed-token expiry against the real clock (it ignores `TimeProvider`), so token-expiry tests assert the configured lifespans instead of moving a fake clock.
- [ ] The idempotency table (`idempotency_keys`) has no cleanup job yet; a key older than 24 h is ignored and replaced only when the same user reuses it, so unused rows accumulate.
- [ ] Scalar: using 2.21.0; decide whether to move to 3.0.0.

## Open decisions

- [ ] **Q1:** hosting (the host must keep one instance always running).
- [ ] **Q2:** managed Postgres, chosen with the host.

## Frontend repo follow-ups (do only when asked)

- [ ] Write the new ADR ("first-party .NET backend with ASP.NET Core Identity") and update ADR 0012's Status, as the handoff asks.
- [ ] Port changes in `docs/endpoints.md` section 10.
- [ ] OpenAPI to TypeScript (`openapi-typescript`), a contract test in CI, then `createApiDataSource()`.

## Housekeeping

- [ ] `docs/open-questions.md` still contains the original question list below the answered table; trim it once Q13 is settled.
