# TODO

Last updated 2026-12-09. **Every endpoint in `docs/endpoints.md` is implemented and tested** (212 unit, 243 integration tests green), including Google sign-in, email through Gmail SMTP, the MCP endpoint for Claude (section 14) and its OAuth server (section 15).

## Pick up here

1. Run the API: `docker compose up -d db`, then `dotnet run --project src/BudgetTracker.Api --launch-profile http` (or restart `dotnet watch`). Scalar at http://localhost:5222/scalar. The `InitialSchema`, `AddOAuth` and `AddGoals` migrations are applied to the local dev database.
2. Try Google sign-in in a browser: open `http://localhost:5222/v1/auth/google/start?redirectTo=http://localhost:3000/auth/callback`. It ends on the frontend URL with `?code=` (POST it to `/v1/auth/exchange` within 60 s). Only Google accounts listed as test users on the consent screen can sign in while it is in Testing.
3. Frontend: the contract changes in `docs/endpoints.md` section 10 (items 1 to 12), then generate types from `/openapi/v1.json` and write the API data source.

## Goals (designed 2026-12-12)

- [x] API: `docs/endpoints.md` section 16 (domain `GoalWindow` + met rule, seven endpoints, `goalEmailsEnabled` on the profile, `GoalCongratulationWorker`, isolation cases). Decisions: frontend ADR 0015.
- [x] Migration `AddGoals` applied to the local dev database (2026-12-12).
- [ ] Frontend (other repo, when asked): `docs/frontend-goals.md`.

## MCP for Claude

- [x] Phase 1: `/mcp` with `list_households`, `list_categories`, `create_transaction` (optional idempotency key as a tool argument). Try it from Claude Code: log in (`POST /v1/auth/login`), then `claude mcp add --transport http budget http://localhost:5222/mcp --header "Authorization: Bearer <accessToken>"` (the token lasts 15 minutes).
- [x] Phase 2, API side: OAuth 2.1 (metadata, dynamic registration, authorize + PKCE, token, refresh, MCP audience). Migration `AddOAuth` (applied to the dev database on 2026-12-09).
- [ ] Phase 2, frontend side (other repo, when asked): the `/oauth/consent` page (section 15) and an ADR ("MCP and OAuth for Claude"). Until it exists, the flow stops at the consent redirect; use a pasted token from Claude Code instead.
- [ ] OAuth follow-ups: token revocation (RFC 7009) and a "connected apps" list so a user can disconnect Claude without a password reset; client ID metadata documents (URL client ids) if Claude moves to them; delete registered clients that never completed a sign-in.
- [ ] If Claude creates duplicates in practice: a soft duplicate check (same household, amount, date and type within a few minutes returns "possible duplicate" unless `confirmDuplicate: true`).
- [ ] Later: a report tool (weekly, monthly, yearly or custom range), probably built on `GetPeriodReport`.
- [ ] Deploy: set `App__PublicBaseUrl` to the public https origin (it is the OAuth issuer and the token audience), then add `https://<host>/mcp` as a custom connector on claude.ai.

## Local secrets

Secrets live in user-secrets (`~/.microsoft/usersecrets/<UserSecretsId>/secrets.json`, outside the repo; the API project has a `UserSecretsId`). The Gmail and Google keys below are set on this machine (the JWT key is optional). Check with `dotnet user-secrets list --project src/BudgetTracker.Api` (prints values: run it yourself). Type the quotes as plain `"`: smart quotes from Notes or a web page end up inside the value. In production the same keys are environment variables, with `__` for `:` (e.g. `Email__Smtp__Password`).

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

Development sends real email (`Email:Sender` = `smtp` in `appsettings.Development.json`); set it to `file` to write `.txt` files instead.

## Before production

- [ ] Google: add the deployed callback `https://<api host>/v1/auth/google/callback` to the OAuth client, and publish the consent screen (Testing mode allows listed test users only).
- [ ] Behind a reverse proxy, add `UseForwardedHeaders` so the Google `redirect_uri` uses the public scheme and host.
- [ ] Logs: in a container, `logs/` disappears on redeploy. Either mount a volume there or set `LogFiles__Enabled=false` and rely on the host's console capture; pick a log backend (Seq, Grafana, Azure Monitor) with the host.
- [ ] Environment: `Email__Sender=smtp` plus the email keys, `Authentication__Google__*`, `Jwt__SigningKey`, `App__FrontendBaseUrl`, `App__PublicBaseUrl`, `Cors__AllowedOrigins__0`, the connection string.

## Known limits and follow-ups

- [ ] Realtime: membership is checked when a stream opens, not continuously; a removed member keeps receiving hints (no data) until they reconnect. Consider closing streams on membership change or token expiry.
- [ ] Realtime feed and Google exchange codes are in-process: fine for one instance (the hosting decision); several instances need Postgres `LISTEN/NOTIFY` behind `IHouseholdChangeFeed` and a shared store behind `IExchangeCodeStore`.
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

- [ ] `docs/open-questions.md` still contains the original question list below the answered table; Q13 is settled, so it can be trimmed.
