# Endpoints: port methods to HTTP

Status: **approved 2026-12-06** (including the 60-day refresh cap and the 500-char note limit). **Implemented 2026-12-06**: every endpoint below, including Google sign-in and real email through Gmail SMTP (Q13). Tests capture email in memory and use a fake Google backchannel. Goals (section 16) added 2026-12-12.
Contract source: `../Budget-tracker/docs/backend-handoff.md` and the ports in `../Budget-tracker/src/data/**/I*Repository.ts`. If this file disagrees with those, they win, or we change both in the same commit (frontend repo owns the contract).

## 1. Conventions (apply to every endpoint)

| Topic | Rule |
| --- | --- |
| Base path | `/v1`. Non-versioned: `/health/live`, `/health/ready`, `/openapi/v1.json`. |
| Wire format | JSON, camelCase. Ids are GUIDs (UUIDv7 generated server-side). Money is `amountCents` (int, > 0 for transactions). Dates `YYYY-MM-DD`. Moments are UTC ISO-8601 with `Z`. |
| Auth | `Authorization: Bearer <jwt>`. **No cookies are set or read.** The actor is the JWT `sub`. Any `userId` / `profileId` / `createdBy` in a body is ignored (not even validated). |
| Household scope | `{householdId}` in the path for collections and creates. For operations addressed by a row id (`/transactions/{id}`) the server loads the row, resolves its household and authorizes. The central check lives in one place (`HouseholdAccess`), not per endpoint. |
| Not a member | `{householdId}` route, caller not an active member (or household does not exist): **403** `household.not-a-member`. Row-id route, row not in a household the caller belongs to: **404** (not visible). |
| Pagination | `?limit=` (1..200, default 50) and `?cursor=` (opaque base64url string). Response `{ "items": [...], "nextCursor": string \| null }`. Bad cursor: 422 `request.invalid-cursor`. |
| Unpaged lists | Plain JSON arrays, with a hard cap (5,000 rows). Over the cap: 422 `request.range-too-large`. |
| Idempotency | `POST` **create** endpoints (marked `IK`) accept `Idempotency-Key` (optional, 8..64 chars, client-generated). Stored per `(userId, key)` for 24h with a hash of method + path + body. Replay returns the original status and body plus `Idempotent-Replayed: true`. Same key, different request: 422 `idempotency.key-reuse`. Same key still running: 409 `idempotency.in-progress`. |
| Concurrency | Edits to transactions carry `version` in the body. Stale: 409 `transaction.stale-version`. |
| Rate limits | `/auth/*` per IP (per-email limiting is covered by account lockout: 5 wrong passwords lock for 15 minutes); invite preview/accept per user; global per-user fallback. Limits come from `RateLimits:*` configuration. Over: 429 `rate-limit.exceeded` with `Retry-After`. |
| Errors | RFC 9457 `application/problem+json`: `{ type, title, status, code, detail, instance, traceId, errors? }` (`instance` is the request path, never the query string). `code` is a stable dotted string (registry in section 11). `detail` is a user-readable sentence (the frontend shows it unchanged). `errors` is `{ field: [messages] }` on validation failures. The adapter derives `DataError.code` from the **HTTP status** (400/422 invalid, 401 unauthenticated, 403 forbidden, 404 not-found, 409 conflict, 429 rate-limited, other 5xx unknown; `network` is client-side only); the dotted `code` is for finer UI branching. |

Permission shorthand used below:

- **Anon**: no token. **Authed**: valid token.
- **Member**: active member of the household. **Admin**: the household's one Admin.
- **Entry-edit**: author, or Admin, or toggle `contributorsCanEditOthers`.
- **Entry-delete**: author, or Admin, or toggle `contributorsCanDeleteOthers`.
- **Cat-manage**: Admin or toggle `contributorsCanManageCategories`.
- **Invite**: Admin or toggle `contributorsCanInvite`.
- Auto-posted rows (`createdBy` null) have **no author** (Q8 answered: Supabase rules as-is). Only Admin or the relevant toggle can edit or delete them, so by default a Contributor cannot undo a posted recurring entry. The Dashboard must hide or disable Undo for those users (frontend follow-up).

Error columns list the dotted codes (HTTP status in the registry). Every endpoint can also return the generic ones (`auth.unauthenticated` 401 when not Anon, `validation.failed` 422, `rate-limit.exceeded` 429, `server.error` 500); they are omitted below.

## 2. Auth (`IAuthRepository`)

| Port method | Endpoint | Request | Response | Auth | Errors |
| --- | --- | --- | --- | --- | --- |
| `signUp` | `POST /v1/auth/register` | `{ email, password, timeZone? }`. Password at least 8 characters (the frontend currently says 6: follow-up). `timeZone` is the IANA zone for the Personal household, default `UTC` (additive; the frontend should send the browser's zone). | `202 { confirmationRequired: true }` (email confirmation is **on in v1**). No tokens; the adapter returns `null`, matching the port's `AuthSession \| null`. Creates user, profile, Personal household and Admin membership atomically, then sends the confirmation email. | Anon | `auth.email-taken` 409, `auth.weak-password` 422, `auth.invalid-email` 422 |
| (confirm email) | `POST /v1/auth/confirm-email` | `{ userId, token }` (from the emailed link; the frontend page POSTs them) | `200 AuthTokens` (signs the user in; saves a login step) | Anon | `auth.confirmation-token-invalid` 422 |
| (resend confirmation) | `POST /v1/auth/resend-confirmation` | `{ email }` | `204` always (no account enumeration); rate-limited per email | Anon | none |
| `signIn` | `POST /v1/auth/login` | `{ email, password }` | `200 AuthTokens` | Anon | `auth.invalid-credentials` 401, `auth.locked-out` 429 (+`Retry-After`), `auth.email-unconfirmed` 403 |
| (forgot password) | `POST /v1/auth/forgot-password` | `{ email }` | `204` always (no account enumeration); sends a reset email if the account exists and has a password | Anon | none |
| (reset password) | `POST /v1/auth/reset-password` | `{ userId, token, newPassword }` | `204`. Revokes **all** the user's refresh tokens. | Anon | `auth.reset-token-invalid` 422, `auth.weak-password` 422 |
| `signInWithOAuth('google', redirectTo)` | `GET /v1/auth/google/start?redirectTo=<url>&timeZone=<iana>` | query only; `redirectTo` must be an absolute http(s) URL on an origin of the allow-list (`Cors:AllowedOrigins` plus `App:FrontendBaseUrl`), no user info. `timeZone` (optional, additive) is the browser's zone, used only if this sign-in creates the account. | `302` to Google (authorization code + PKCE). Browser navigation, not `fetch`. Sets only the transient correlation cookie (`path=/v1/auth/google/callback`, HttpOnly, SameSite=Lax). | Anon | `auth.redirect-not-allowed` 400, `auth.provider-not-configured` 404 (no Google client configured); both problem+json, nothing redirected |
| (completes OAuth) | `GET /v1/auth/google/callback` | provider params (handled by the Google authentication handler, not a controller) | `302` to `redirectTo?code=<one-time>`; on any failure (cancelled, state or cookie mismatch, unverified email, unconfirmed account with that email) `redirectTo?error=auth.external-login-failed`. Creates user + profile + Personal household atomically on first login. Never sets an auth cookie. | Anon | `auth.external-login-failed` (via redirect) |
| (completes OAuth) | `POST /v1/auth/exchange` | `{ code }` (60s, single use, stored hashed) | `200 AuthTokens` | Anon | `auth.exchange-code-invalid` 401 |
| `getSession` (after a reload the client first calls `refresh`) | `GET /v1/auth/session` | none | `200 { user: { id, email } }` | Authed | none |
| (session keep-alive) | `POST /v1/auth/refresh` | `{ refreshToken }` | `200 AuthTokens`; old refresh token is consumed | Anon (the refresh token is the credential) | `auth.refresh-invalid` 401, `auth.refresh-reuse-detected` 401 (whole family revoked) |
| `signOut` | `POST /v1/auth/logout` | `{ refreshToken }` | `204`. Always 204, even for an unknown token, so it is safe to retry. Revokes the token's family. | Anon | none |
| `onAuthStateChange` | none | client-side event emitter | n/a | n/a | n/a |

`AuthTokens` = `{ accessToken, expiresIn (seconds), refreshToken, user: { id, email } }`. The access JWT carries only `sub`, `email`, `jti`, `exp`. Access ~15 min. Refresh token: opaque random, stored hashed, rotating, with an absolute lifetime cap of 60 days.

Email flows (Q3 and Q4 answered: both in v1):
- None of the confirm / resend / forgot / reset operations exist in `IAuthRepository` today. The frontend needs new port methods and screens (a "check your email" state after sign-up, a confirm landing page, forgot and reset pages). Listed in section 10.
- Links in emails point at the **frontend** (`{FrontendBaseUrl}/confirm-email?userId=&token=` and `/reset-password?...`). `FrontendBaseUrl` comes from configuration and is validated against the same allow-list as `redirectTo`. The page reads the token and POSTs it in a body; single-use, short expiry (confirm 24 h, reset 1 h). These are the only tokens that ever appear in a URL, which is unavoidable for emailed links.
- Google users arrive with a confirmed email. A Google sign-in whose email matches an existing password account links to it only if that email is confirmed.
- Email sending sits behind `IEmailSender`, chosen by `Email:Sender`: `smtp` (Gmail: `smtp.gmail.com:587`, STARTTLS, app password; Development uses it), `file` (writes `.txt` files), `none`. Tests use an in-memory sender. With `smtp`, startup fails if `Email:Smtp:Username`, `Email:Smtp:Password` or `Email:FromAddress` is missing.

## 3. Profile (`IProfileRepository`)

The `authUserId` argument is ignored; the profile is the caller's own.

| Port method | Endpoint | Request | Response | Auth | Errors |
| --- | --- | --- | --- | --- | --- |
| `getByAuthUserId` | `GET /v1/profile` | none | `200 UserProfile`. Adapter maps `404` to `null`. | Authed | `profile.not-found` 404 |
| `update` | `PATCH /v1/profile` | `{ displayName, currency, budgetPeriodStartDay, monthlyBudgetTargetCents, onboardingCompletedAt }` (all five, as in `ProfileUpdate`) | `200 UserProfile` | Authed | `validation.failed` 422 |

Rules:
- `onboardingCompletedAt`: any non-null value means "complete"; the **server stamps now()** if it is still null. `null` in the request never un-onboards.
- `currency` and `budgetPeriodStartDay` are stored on the **Personal household** only. `GET`/`PATCH /profile` project to and from it so the frontend keeps working until its contract step removes them from `UserProfile` (Q11). `monthlyBudgetTargetCents` stays on the profile (deprecated, retained).
- Validation: `displayName` null or 1..80 chars, `currency` ISO 4217 3 letters, `budgetPeriodStartDay` 1..28.

## 4. Households (`IHouseholdRepository`)

| Port method | Endpoint | Request | Response | Auth | Errors |
| --- | --- | --- | --- | --- | --- |
| `listForProfile` | `GET /v1/households` | none (the `profileId` argument is ignored) | `200 Household[]` (active memberships only, with caller's `role` and `permissions`) | Authed | none |
| `create` | `POST /v1/households` `IK` | `NewHousehold` `{ name, currency, periodStartDay, timeZone }` | `201 Household` + `Location`; adapter returns `.id` | Authed | `household.time-zone-unknown` 422 |
| `updateSettings` | `PUT /v1/households/{householdId}/settings` | `HouseholdSettings` `{ name, currency, periodStartDay, timeZone, permissions{4 toggles} }` | `200 Household` | Admin | `household.not-a-member` 403, `household.admin-only` 403, `household.time-zone-unknown` 422, `household.time-zone-required` 422 (cannot be cleared) |
| `listPeople` | `GET /v1/households/{householdId}/people` | none | `200 HouseholdMember[]` (current and former, with `leftAt`) | Member | `household.not-a-member` 403 |
| `removeMember` | `DELETE /v1/households/{householdId}/members/{profileId}` | none | `204`. Soft-ends membership (`leftAt`); entries stay. | Admin | `household.admin-only` 403, `household.use-leave` 422 (removing yourself), `household.person-not-member` 422 |
| `transferAdmin` | `POST /v1/households/{householdId}/admin-transfer` | `{ profileId }` | `204`. Caller becomes Contributor. | Admin | `household.admin-only` 403, `household.person-not-member` 422 |
| `leave` | `POST /v1/households/{householdId}/leave` | `{ deleteIfLast: boolean }` | `204`. Admin leaving auto-transfers to earliest `joinedAt`. Last member out with `deleteIfLast=true` deletes the household and everything in it. | Member | `household.personal-protected` 422, `household.last-member-needs-confirm` 409 (last member, `deleteIfLast` false) |
| `listPendingInvites` | `GET /v1/households/{householdId}/invites` | none | `200 PendingInvite[]` (unused, unrevoked, unexpired). Admin sees all; a Contributor sees their own. | Member | `household.not-a-member` 403 |
| `createInvite` | `POST /v1/households/{householdId}/invites` `IK` | none | `201 CreatedInvite { id, token, expiresAt }`. Token shown once; only its hash is stored. Single use, 7 days. | Invite | `household.invite-not-allowed` 403, `household.personal-protected` 422 |
| `revokeInvite` | `DELETE /v1/invites/{inviteId}` | none | `204` | Admin or the inviter | `invite.not-found` 404 (also for used/revoked/not yours), `household.invite-not-allowed` 403 |
| `previewInvite` | `POST /v1/invites/preview` | `{ token }` (body, so the secret never lands in a URL or access log) | `200 InvitePreview` | Authed | `invite.invalid-or-expired` 422 |
| `acceptInvite` | `POST /v1/invites/accept` | `{ token }` | `200 { householdId }`; adapter returns the id. Joins as Contributor. | Authed | `invite.invalid-or-expired` 422, `household.already-member` 409 |

Constraints enforced by the database, not only code: one active Admin per household, one active membership per person per household (partial unique indexes), `periodStartDay` 1..28, `timeZone` a valid IANA id. Personal households cannot be left, deleted, or invited into. Registration creates the profile, Personal household and Admin membership in one transaction.

## 5. Categories (`ICategoryRepository`)

`householdId` and ownership come from the path and token; `CategoryCreate.userId` is ignored. Category `userId` on the wire becomes `householdId` (null for system categories), see section 10.

| Port method | Endpoint | Request | Response | Auth | Errors |
| --- | --- | --- | --- | --- | --- |
| `listAvailable` | `GET /v1/households/{householdId}/categories` | none | `200 Category[]`, system + household's own, name-ordered | Member | `household.not-a-member` 403 |
| `listAvailablePage` | `GET /v1/households/{householdId}/categories/page?limit=&cursor=` | query | `200 { items: Category[], nextCursor }`, newest-created first, keyset on `(createdAt, id)` | Member | `household.not-a-member` 403, `request.invalid-cursor` 422 |
| `create` | `POST /v1/households/{householdId}/categories` `IK` | `{ name, colorHex, icon \| null }` | `201 Category` | Cat-manage | `household.not-a-member` 403, `category.manage-not-allowed` 403, `category.name-taken` 409 (unique per household), `validation.failed` 422 |
| `update` | `PUT /v1/categories/{categoryId}` | `{ name, colorHex, icon \| null }` | `200 Category` | Cat-manage | `category.not-found` 404, `category.system-readonly` 403, `category.manage-not-allowed` 403, `category.name-taken` 409 |
| `delete` | `DELETE /v1/categories/{categoryId}` | none | `204`. Its transactions fall back to Uncategorized (see note). | Cat-manage | `category.not-found` 404, `category.system-readonly` 403, `category.manage-not-allowed` 403, `category.in-use-by-recurring` 409 |

Delete note: transactions fall back to Uncategorized (`categoryId` null) as today. Recurring templates **require** a category, so deleting a category that a template still uses is refused (`category.in-use-by-recurring`) rather than orphaning the template. (Supabase would have hit an FK error here; this makes it explicit. Flag if you prefer another behaviour.)

## 6. Transactions (`ITransactionRepository`)

`Transaction` on the wire: `id, householdId, categoryId, type, amountCents, note, transactionDate, createdAt, createdBy, updatedBy, updatedAt, version, recurringTransactionId, recurringOwnerId`. `userId` is dropped (section 10). `createdBy/updatedBy/updatedAt/version` are server-stamped.

| Port method | Endpoint | Request | Response | Auth | Errors |
| --- | --- | --- | --- | --- | --- |
| `listPage` | `GET /v1/households/{householdId}/transactions?from=&to=&limit=&cursor=` | `from`/`to` optional `YYYY-MM-DD`, half-open `[from, to)` | `200 { items: Transaction[], nextCursor }`, ordered `(transactionDate, id)` descending | Member | `household.not-a-member` 403, `request.invalid-cursor` 422, `validation.failed` 422 (`to <= from`) |
| `listInRange` | `GET /v1/households/{householdId}/transactions/range?start=&end=` | both required, half-open | `200 Transaction[]` ascending by `(transactionDate, id)`, at most 5,000 rows | Member | `household.not-a-member` 403, `request.range-too-large` 422, `validation.failed` 422 |
| `create` | `POST /v1/households/{householdId}/transactions` `IK` | `{ categoryId \| null, type, amountCents, note \| null, transactionDate }` | `201 Transaction` | Member | `household.not-a-member` 403, `transaction.category-unavailable` 422 (category is neither system nor this household's), `validation.failed` 422 |
| `createForRecurringOccurrence` | **none, internal** | n/a | n/a | n/a | n/a |
| `update` | `PUT /v1/transactions/{transactionId}` | `{ categoryId \| null, type, amountCents, note \| null, transactionDate, version }` | `200 Transaction` (version incremented) | Entry-edit | `transaction.not-found` 404, `transaction.edit-not-allowed` 403, `transaction.stale-version` 409, `transaction.category-unavailable` 422 |
| `delete` | `DELETE /v1/transactions/{transactionId}` | none | `204`. If the row was posted by a template, this has **undo semantics** (occurrence flipped to `skipped` in the same transaction) so it can never silently re-post. | Entry-delete | `transaction.not-found` 404, `transaction.delete-not-allowed` 403 |

Rules:
- `amountCents` integer 1..2,147,483,647. `note` null or max 500 chars. `transactionDate` any valid date.
- **Note default**: a transaction linked to a template and saved without a note takes the template's name. Applied in the domain code for every writer (worker, undo-then-edit, etc.). Clients cannot link a transaction to a template, so `recurringTransactionId` is **not accepted** on create.
- A row can never move between households (no `householdId` in update).
- **`createForRecurringOccurrence` has no endpoint.** Auto-posting is server-owned (`ReconcileService`, idempotent via the unique `(recurring_transaction_id, transaction_date)` index and raw `ON CONFLICT DO NOTHING`). The frontend port should drop this method (section 10, item 6).
- **Dual entry (later):** add `POST /v1/transactions` with `{ householdIds: [...], ...fields }` returning `{ items: Transaction[] }`. It is purely additive, so nothing here changes. That is why the v1 create is nested under the household.

## 7. Recurring (`IRecurringTransactionRepository`)

`RecurringTransaction` on the wire: `id, householdId, createdBy, categoryId, name, amountCents, kind, frequency, monthlyRule, firstDueDate, active, createdAt, deactivatedAt` (`userId` becomes `createdBy`). `monthlyRule` is the frontend's tagged union: `{ type: "day-of-month", day }` or `{ type: "nth-weekday", weekday, nth }` (`type` may appear anywhere in the object). Lists are ordered active first, then oldest-created first.

Permissions here follow the handoff (§10.6): **create** any Member; **update / deactivate / delete / skip** the template's creator, or Admin, or the matching toggle (edit toggle for update, deactivate and skip; delete toggle for delete). (Q9 answered: follow the handoff; the old Supabase RLS was more permissive.)

| Port method | Endpoint | Request | Response | Auth | Errors |
| --- | --- | --- | --- | --- | --- |
| `listActive` | `GET /v1/households/{householdId}/recurring?active=true` | query | `200 RecurringTransaction[]` | Member | `household.not-a-member` 403 |
| `listAll` | `GET /v1/households/{householdId}/recurring` | none | `200 RecurringTransaction[]` (active or not) | Member | `household.not-a-member` 403 |
| `create` | `POST /v1/households/{householdId}/recurring` `IK` | `{ categoryId, name, amountCents, kind, frequency, monthlyRule \| null, firstDueDate }` | `201 RecurringTransaction`. After commit, reconciles **this household inline**, so anything due today posts immediately. | Member | `household.not-a-member` 403, `recurring.category-unavailable` 422, `recurring.rule-mismatch` 422 (`monthlyRule` non-null iff monthly), `validation.failed` 422 |
| `update` | `PUT /v1/recurring/{recurringId}` | same body as create | `200 RecurringTransaction`; inline reconcile as above. Only future occurrences change; posted rows keep their amount. | Edit | `recurring.not-found` 404, `recurring.edit-not-allowed` 403, `recurring.category-unavailable` 422, `recurring.rule-mismatch` 422 |
| `deactivate` | `POST /v1/recurring/{recurringId}/deactivate` | none | `200 RecurringTransaction` (`active=false`, `deactivatedAt=now`). Idempotent. | Edit | `recurring.not-found` 404, `recurring.edit-not-allowed` 403 |
| `delete` | `DELETE /v1/recurring/{recurringId}` | none | `204`. One DB transaction: null `transactions.recurring_transaction_id` for its rows, then delete the template (occurrences cascade). Confirmed transactions survive. | Delete | `recurring.not-found` 404, `recurring.delete-not-allowed` 403 |
| `hasConfirmedHistory` | `GET /v1/recurring/{recurringId}/confirmed-history` | none | `200 { hasConfirmedHistory: boolean }` | Member of its household | `recurring.not-found` 404 |
| `listOccurrencesInRange` | `GET /v1/recurring/occurrences?ids=<guid>&ids=<guid>&start=&end=` | `ids` repeated, max 200; half-open `[start, end)` on `occurrenceDate` | `200 RecurringOccurrence[]` (resolved only: confirmed/skipped). Ids the caller cannot see are silently omitted (RLS-like). | Authed | `request.too-many-ids` 422, `validation.failed` 422 |
| `recordConfirmed` | **none, internal** | n/a | n/a | n/a | n/a |
| `recordSkipped` (undo a posted occurrence) | `POST /v1/recurring/occurrences/{occurrenceId}/undo` | none | `200 RecurringOccurrence` (status `skipped`, `transactionId` null). One transaction: delete the linked transaction and flip the occurrence. Idempotent. | Entry-delete on the linked transaction | `occurrence.not-found` 404, `transaction.delete-not-allowed` 403 |
| `recordSkipped` (pre-emptive skip) | `POST /v1/recurring/{recurringId}/occurrences/skip` | `{ occurrenceDate }` | `200 RecurringOccurrence` (status `skipped`). Idempotent if already skipped. | Edit | `recurring.not-found` 404, `recurring.edit-not-allowed` 403, `occurrence.not-a-due-date` 422 (date not on the template's schedule), `occurrence.already-confirmed` 409 (use undo) |
| `listRecentlyConfirmed` | `GET /v1/households/{householdId}/recurring/recently-posted?since=YYYY-MM-DD` | `since` on `occurrenceDate`, on or after | `200 { occurrence, recurringTransaction, transaction }[]` | Member | `household.not-a-member` 403 |
| (repair, **not used by the app**) | `POST /v1/households/{householdId}/recurring/reconcile` | none | `200 { posted, skippedAsDuplicate }`. Runs `ReconcileHouseholdAsync` for that household. | Member (Q10 answered: any member) | `household.not-a-member` 403 |

Server rules (from the handoff, section 10):
- For `nth-weekday` templates the server **derives `firstDueDate`** (current month, roll to next if past) and ignores the client's value on create and update. Day-of-month 1..28; weekday 0..6 (Sunday = 0); `nth` 1,2,3,4 or -1.
- Category required. `(recurringTransactionId, occurrenceDate)` unique on occurrences.
- The worker is not an endpoint. `RecurringReconcileWorker` is a `BackgroundService` on an hourly `PeriodicTimer`, per-household "today" from the household's IANA zone, a Postgres advisory lock so only one instance sweeps, one DB transaction per occurrence, per-household failure isolation, a system actor writing `createdBy = null`.

## 8. Reports (`IReportRepository`)

| Port method | Endpoint | Request | Response | Auth | Errors |
| --- | --- | --- | --- | --- | --- |
| `getPeriodReport` | `GET /v1/households/{householdId}/reports/period?currentStart=&currentEnd=&previousStart=&previousEnd=` | four `YYYY-MM-DD` dates, each range half-open | `200 PeriodReport { comparison, weeks[], currentByCategory }` | Member | `household.not-a-member` 403, `validation.failed` 422 (end <= start, or a range over 400 days) |

Amounts in the report are JSON integers that may exceed 32 bits (sums). Math is a port of `src/shared/services/report-compute.util.ts` (`Domain/Reports/ReportMath.cs`, tests ported case for case): expenses only feed spend-by-category; `deltaPercent` is null when the previous value is 0; `byCategory` deltas are largest absolute change first; weeks are 7-day slices from the Period start with a possibly shorter final slice. Tests reuse the frontend's fixtures.

## 9. Platform endpoints

| Endpoint | Purpose | Auth |
| --- | --- | --- |
| `GET /health/live` | process is up | Anon |
| `GET /health/ready` | database reachable and migrations applied | Anon |
| `GET /openapi/v1.json` | OpenAPI 3.1 document (the shared artifact with the frontend) | Anon in dev, configurable in prod |

## 10. Deltas from the current ports (frontend asks)

The API is designed so these are small adapter or port edits, but a few cannot be hidden in the adapter. All of them are changes in the **frontend repo**, to land together with this document per the handoff.

1. **Remove caller-supplied identity** from `TransactionCreate`, `CategoryCreate`, `RecurringTransactionCreate` (`userId`) and from `listForProfile(profileId)`, `getByAuthUserId(authUserId)`, `update(authUserId, ...)`. They are ignored by the API either way.
2. **Opaque cursors.** The ports use transparent cursors (`{ transactionDate, id }`, `{ createdAt, id }`) and return bare arrays, so the adapter cannot build an opaque `nextCursor`. Proposed: `listPage` and `listAvailablePage` take `cursor?: string` and return `{ items, nextCursor }` (Q7).
3. **Wire shape changes:** `Transaction` gains `householdId`, `updatedBy`, `updatedAt`, `version`, `recurringTransactionId` and loses `userId`. `Category.userId` becomes `householdId`. `RecurringTransaction.userId` becomes `createdBy`. The adapter maps to the current types until the contract step lands.
4. **`TransactionUpdate` gains `version`** (required). This is the optimistic-concurrency rule the handoff already plans.
5. **`updateSettings`, `create`, `acceptInvite` return objects** (`Household`, `Household`, `{ householdId }`); adapters unwrap to the current `void` / `string`.
6. **Drop** `ITransactionRepository.createForRecurringOccurrence` and `IRecurringTransactionRepository.recordConfirmed` (server-owned, no client path). **Split** `recordSkipped` into `undoOccurrence(occurrenceId)` and `skipUpcoming(recurringId, occurrenceDate)`, matching handoff section 12 step 1.
7. **`onboardingCompletedAt`** in `ProfileUpdate`: the server stamps the time; the client value only signals intent (section 3).
8. **Email flows** (confirm, resend, forgot, reset) need new `IAuthRepository` methods and screens (section 2). `signUp` now always returns `null` (confirmation required) until the user confirms.
9. **Undo for auto-posted entries** is Admin or toggle only (Q8), so the Recently posted list must hide Undo for Contributors without the delete toggle.
10. **Google sign-in**: navigate the browser to `/v1/auth/google/start?redirectTo=<frontend callback page>&timeZone=<browser zone>`; the callback page reads `?code=` and POSTs it to `/v1/auth/exchange` within 60 seconds, or shows `?error=`. New port flow, replacing Supabase's OAuth.
11. **Sign-up** sends the browser's IANA `timeZone` (optional, default UTC) and the password rule becomes "at least 8 characters" (was 6).
12. **Realtime** (section 12): subscribe with `fetch` streaming and the bearer token; on `household.changed`, invalidate the listed resources' queries.

## 11. Error code registry (stable; additions are non-breaking, renames are breaking)

| HTTP | `DataError.code` | `code` values |
| --- | --- | --- |
| 400 | invalid | `request.malformed`, `auth.redirect-not-allowed`, `oauth.invalid-request`, `oauth.invalid-client`, `oauth.invalid-redirect-uri`, `oauth.unsupported-response-type`, `oauth.invalid-target`, `oauth.invalid-grant`, `oauth.unsupported-grant-type`, `oauth.invalid-client-metadata` (on `/oauth/*` these are sent in the RFC 6749 format instead, see section 15) |
| 401 | unauthenticated | `auth.unauthenticated`, `auth.invalid-credentials`, `auth.refresh-invalid`, `auth.refresh-reuse-detected`, `auth.exchange-code-invalid`, `auth.external-login-failed` (only ever delivered as `?error=` on the Google redirect) |
| 403 | forbidden | `household.not-a-member`, `household.admin-only`, `household.invite-not-allowed`, `category.manage-not-allowed`, `category.system-readonly`, `transaction.edit-not-allowed`, `transaction.delete-not-allowed`, `recurring.edit-not-allowed`, `recurring.delete-not-allowed`, `auth.email-unconfirmed` |
| 404 | not-found | `profile.not-found`, `goal.not-found`, `category.not-found`, `transaction.not-found`, `recurring.not-found`, `occurrence.not-found`, `invite.not-found`, `resource.not-found`, `auth.provider-not-configured` |
| 409 | conflict | `auth.email-taken`, `goal.already-exists`, `category.name-taken`, `category.in-use-by-recurring`, `transaction.stale-version`, `household.already-member`, `household.last-member-needs-confirm`, `occurrence.already-confirmed`, `idempotency.in-progress` |
| 422 | invalid | `validation.failed`, `auth.confirmation-token-invalid`, `auth.reset-token-invalid`, `request.invalid-cursor`, `request.range-too-large`, `request.too-many-ids`, `auth.weak-password`, `auth.invalid-email`, `household.time-zone-unknown`, `household.time-zone-required`, `household.personal-protected`, `household.use-leave`, `household.person-not-member`, `invite.invalid-or-expired`, `transaction.category-unavailable`, `recurring.category-unavailable`, `recurring.rule-mismatch`, `occurrence.not-a-due-date`, `idempotency.key-reuse` |
| 429 | rate-limited | `rate-limit.exceeded`, `auth.locked-out` |
| 5xx | unknown | `server.error` |

Mapping notes: Supabase used SQLSTATE `23514` for "invalid" business rules (invalid invite, personal household, wrong member), so those are 422 here to keep the same `DataError.code`. The old `42501` cases are 403.

## 12. Realtime (`GET /v1/households/{householdId}/events`)

Server-Sent Events, Member only (`household.not-a-member` 403 before the stream opens). The browser `EventSource` cannot send an `Authorization` header and there are no cookies, so (Q12) the client reads the stream with `fetch` streaming (e.g. `@microsoft/fetch-event-source`) and the bearer token.

| Event | Data | Meaning |
| --- | --- | --- |
| `ready` | `{}` | The subscription is live; nothing published after it is missed. Sent first. |
| `household.changed` | `{ householdId, resources: string[] }` | Some of the household's data changed and is committed. `resources` is a subset of `transactions`, `categories`, `recurring`, `members`, `settings`. A hint only: the client refetches, it never treats this as data. |
| `heartbeat` | `{}` | Sent after 25 seconds of quiet so proxies keep the stream open. |

Notes: hints are published only after the commit (a failed write publishes nothing) and include the worker's auto-posts. Membership and the token are checked when the stream opens; a client should reconnect when its access token is refreshed. The feed is in-process (one API instance, matching the hosting decision); several instances would need Postgres `LISTEN/NOTIFY` behind the same interface.

## 13. Deferred (not in v1)

- **Dual entry**: additive endpoint described in section 6.

## 14. MCP (`/mcp`, for Claude)

The same use cases as the REST API, exposed as MCP tools for Claude (Claude Code now; claude.ai once deployed with OAuth, phase 2). In-process, Streamable HTTP, stateless, at `POST /mcp`. Not part of the frontend contract.

- **Auth**: `Authorization: Bearer <token>`; the actor is the token's `sub`, never a tool argument. Tokens come from the OAuth flow in section 15 (audience = the MCP resource). No token: 401 with `WWW-Authenticate: Bearer resource_metadata="{App:PublicBaseUrl}/.well-known/oauth-protected-resource/mcp"`, which is how Claude discovers OAuth. The app's own access tokens are also accepted when `Mcp:AcceptApiTokens` is true (Development only, for pasting a token into Claude Code); otherwise 403.
- **Membership**: every tool that takes `householdId` checks it through `McpAccess` (the counterpart of the REST filter) and answers `household.not-a-member`. `McpIsolationTests` fails the build if a household tool has no isolation case.
- **Results**: success is the JSON value as `structuredContent` (and as text); failure is `isError: true` with `{ code, message, errors }`, using the registry codes in section 11.

| Tool | Arguments | Returns | Errors |
| --- | --- | --- | --- |
| `list_households` | none | `{ households: Household[] }` (as `GET /v1/households`) | none |
| `list_categories` | `householdId` | `{ categories: Category[] }` (system + the household's own) | `household.not-a-member` |
| `list_transactions` | `householdId`, `startDate`, `endDate` (`YYYY-MM-DD`, both inclusive; the same date twice for one day) | `{ transactions: Transaction[] }`, oldest first (as `GET .../transactions/range`, whose `end` is exclusive) | `household.not-a-member`, `validation.failed`, `request.range-too-large` |
| `create_transaction` | `householdId`, `type` (`expense`/`income`), `amountCents`, `transactionDate` (`YYYY-MM-DD`), `categoryId?`, `note?`, `idempotencyKey?` (8..64) | the created `Transaction` | `household.not-a-member`, `validation.failed`, `transaction.category-unavailable`, `idempotency.key-reuse`, `idempotency.in-progress` |

**Which household**: the tool descriptions tell Claude to use the Personal household unless the user names a group, and to ask when a named group matches more than one household or none. This is guidance to the model, not enforced by the server: `householdId` stays required and is always checked for membership.

**Duplicate check**: before `create_transaction`, the tool description tells Claude to call `list_transactions` for the date(s) involved. An existing transaction with the same `transactionDate`, `type`, `amountCents` and `categoryId` (both without a category also match) is a likely duplicate; the note is ignored, because it can be anything. Claude shows each likely duplicate and asks the user to add it anyway or skip it, and records the rest straight away. Like the household choice, this is guidance to the model, not enforced: the server never refuses a transaction for looking like another one (two $5 coffees on one day are real).

**Idempotency for MCP**: Claude cannot send an `Idempotency-Key` header, so `create_transaction` takes the key as an **optional** argument, generated by Claude once per intended transaction and reused only on retry. Without a key there is no deduplication (as with REST without the header); the protection only works when Claude reuses the key on a retry, which models do inconsistently, so it is optional rather than required. It goes through the same store and rule as the REST filter (`IdempotentExecution`: per user, 24 h). Same key + same arguments: the first result is replayed, with an extra text note saying so. Same key + different arguments: `idempotency.key-reuse`. The hash covers the tool name, so a REST key and an MCP key never replay each other. Expected failures are stored and replayed too; unexpected ones free the key.

**Planned**: a report tool (weekly, monthly, yearly or a custom range), read-only.

## 15. OAuth 2.1 for MCP clients (`/oauth/*`, `/.well-known/*`)

A minimal authorization server so Claude can sign in to `/mcp` by itself: authorization code + PKCE (S256 only), dynamic client registration, rotating refresh tokens. Built on the same `TokenService` as the app's own sign-in. Not part of the frontend data contract, except the consent page.

**Exceptions to section 1, on purpose**: these routes are outside `/v1` (OAuth and RFC 8414 / 9728 fix the paths), and `/oauth/*` answers errors in the RFC 6749 format `{ "error": "invalid_grant", "error_description": "..." }` (snake_case, `invalid_client` = 401, the rest 400; the dotted codes are in the registry, section 11). The API still renders no page and sets no cookie: the user signs in and approves on the frontend.

| Endpoint | Purpose |
| --- | --- |
| `GET /.well-known/oauth-protected-resource/mcp` (also without `/mcp`) | RFC 9728: `resource` = `{App:PublicBaseUrl}/mcp`, `authorization_servers` = `[App:PublicBaseUrl]`. |
| `GET /.well-known/oauth-authorization-server` | RFC 8414: authorize / token / register endpoints, `code` only, `authorization_code` + `refresh_token`, `S256` only, client auth `none` / `client_secret_post` / `client_secret_basic`, `iss` in responses. |
| `POST /oauth/register` | RFC 7591, anonymous, rate-limited (`auth`). `redirect_uris` (1..10): https, or http on a loopback address, no fragment. Default public client (`none`); `client_secret_*` get a `client_secret` once. Errors: `invalid_redirect_uri`, `invalid_client_metadata`. |
| `GET /oauth/authorize` | Validates `client_id`, `redirect_uri` (exact; a loopback URI may change port, RFC 8252), `response_type=code`, `code_challenge` + `S256`, `resource` (absent or the MCP resource). Unknown client or redirect: 400 here, never redirected. Other errors: 302 to the redirect URI with `error`, `state`, `iss`. Valid: 302 to `{App:FrontendBaseUrl}/oauth/consent` with the same query string. |
| `GET /v1/auth/oauth/authorization?<same query>` | Bearer (the app's own token). For the consent page: `{ clientId, clientName, redirectUri, resource }`, or problem+json with the codes above. |
| `POST /v1/auth/oauth/authorizations` | Bearer. Body: `{ responseType, clientId, redirectUri, codeChallenge, codeChallengeMethod, state, scope, resource, approve }`. Revalidates, then `200 { redirectTo }`: on approve the redirect URI with `code` (single use, 60 s, in memory, hashed), `state`, `iss`; on deny with `error=access_denied`. The page navigates to `redirectTo` and nowhere else. |
| `POST /oauth/token` | Form-encoded. `grant_type=authorization_code` (`client_id`, `code`, `redirect_uri`, `code_verifier`, optional `resource`) or `refresh_token` (`client_id`, `refresh_token`). Confidential clients add `client_secret` or HTTP Basic. `200 { access_token, token_type: "Bearer", expires_in, refresh_token }`, `Cache-Control: no-store`. Errors: `invalid_client`, `invalid_request`, `invalid_grant`, `invalid_target`, `unsupported_grant_type`. |

**Tokens**: the access token is the usual JWT (15 min) with `aud` = the MCP resource, so it works on `/mcp` and gets 403 on `/v1`. The refresh token belongs to that client's family (`refresh_tokens.client_id`, `audience`): the same rotation and reuse detection (reuse revokes the family), 60-day cap, and it is unknown to `/v1/auth/refresh`, just as app refresh tokens are unknown to `/oauth/token`. A password reset revokes these too.

**Consent page (frontend, to build)**: route `/oauth/consent`, behind sign-in (so email or Google). Read the query string, `GET /v1/auth/oauth/authorization` with it to show "Claude wants to access your Budget Tracker", then `POST /v1/auth/oauth/authorizations` with `approve` true or false and set `window.location` to `redirectTo`. On problem+json, show "this link is invalid" and do not redirect.

## 16. Goals (`IGoalRepository`), implemented 2026-12-12

Why and the rules in words: [ADR 0015](../../Budget-tracker/docs/adr/0015-goals.md) and `CONTEXT.md` (Goal, Goal Window, Reward). Frontend part: `backend-handoff.md` §7 and the self-contained handoff [`frontend-goals.md`](frontend-goals.md).

**Exceptions to section 1, on purpose:** Goals are **user-scoped**, not Household-scoped. There is no `{householdId}` in the path; the server always measures the caller's Personal household. A goal id that isn't the caller's gives 404 `goal.not-found`. The two id routes are in `IsolationMatrix` (another user's goal answers 404 `goal.not-found`); the rest are covered in `GoalsTests` ("user A can never read, edit, delete or celebrate B's goals").

Wire type `Goal`:

```
{ id, cadence: "monthly" | "half-yearly" | "yearly",
  windowStart, windowEnd,            // YYYY-MM-DD, half-open [start, end)
  limitCents, rewardName, rewardCents,
  currency,                          // the Personal household's, at read time
  spentCents,                        // expenses in the Personal household within the window, live
  status: "active" | "met" | "missed",
  celebratedAt, createdAt, updatedAt }   // celebratedAt: UTC moment or null
```

`status`: `active` while today (Personal household zone) is before `windowEnd`. After that, `met` if `spentCents <= limitCents - rewardCents`, else `missed`. Always computed on read, never stored, so a late expense can flip it.

| Port method | Endpoint | Request | Response | Auth | Errors |
| --- | --- | --- | --- | --- | --- |
| `listCurrent` | `GET /v1/goals/current` | none | `200 [{ cadence, windowStart, windowEnd, goal: Goal \| null }]`, always three rows (monthly, half-yearly, yearly). `goal` is the one stored for today's window start (the unique key), so after a Period-day change an older goal is no longer "current" but stays in the history. | Authed | none beyond the generic ones |
| `listPage` | `GET /v1/goals?limit=&cursor=` | paging as section 1 | `200 { items: Goal[], nextCursor }`, newest `windowStart` first | Authed | `request.invalid-cursor` 422 |
| `create` | `POST /v1/goals` IK | `{ cadence, limitCents, rewardName, rewardCents }` | `201 Goal`. The server sets the window to the **current** one for that cadence. | Authed | `goal.already-exists` 409, `validation.failed` 422, `request.malformed` 400 (unknown `cadence`, e.g. `weekly`) |
| `update` | `PATCH /v1/goals/{id}` | `{ limitCents, rewardName, rewardCents }` (all three) | `200 Goal` | Authed, owner | `goal.not-found` 404, `validation.failed` 422 |
| `remove` | `DELETE /v1/goals/{id}` | none | `204` | Authed, owner | `goal.not-found` 404 |
| `listPendingCelebrations` | `GET /v1/goals/pending-celebrations` | none | `200 Goal[]`: window ended, `met`, `celebratedAt` null | Authed | none beyond the generic ones |
| `markCelebrated` | `POST /v1/goals/celebrations` | `{ goalIds: [] }` (1..20) | `204`. Stamps `celebratedAt` on the caller's own goals among the ids that are still null; other ids are ignored, so it is safe to repeat. | Authed | `request.too-many-ids` 422, `validation.failed` 422 (empty list) |

Rules:
- **Windows** (`Domain/Goals/GoalWindow`, unit-tested without a database): monthly = the Period containing today; half-yearly = six Periods starting with the Period that contains 1 Jan or 1 Jul; yearly = twelve Periods starting with the Period that contains 1 Jan. Built from the Personal household's `periodStartDay` and "today" in its zone (`TimeProvider`). `windowStart`/`windowEnd` are **stored on the row at create** and never move, even if the Period day changes later.
- **One per cadence per window**: unique `(user_id, cadence, window_start)`. Deleting frees the slot. Cadence and window can't be edited.
- **Edits at any time**, including after the window ended (the user is trusted). Editing doesn't clear `celebratedAt` or `notifiedAt`.
- **Validation**: `limitCents` > 0, `0 <= rewardCents < limitCents`, `rewardName` 1..80 chars (trimmed). No checks between a user's goals (the frontend warns, ADR 0015).
- **Spent**: `SUM(amount_cents)` of `type = expense` transactions in the Personal household with `transaction_date` in `[windowStart, windowEnd)`. Lists compute it in one grouped query, not one per goal.
- **No realtime event** (the feed is per Household). The frontend refetches goals when it refetches transactions.
- **No MCP tool** in v1. Expenses Claude records already move the goals.

**Email** (opt-in): `UserProfile` gains `goalEmailsEnabled: boolean` (default `false`). `PATCH /v1/profile` accepts it as an **optional** sixth field (absent = unchanged). `GoalCongratulationWorker` (`Infrastructure/Goals`, options section `GoalEmails`: `WorkerEnabled`, `SweepIntervalMinutes`) is a `BackgroundService` on an hourly `PeriodicTimer` behind a Postgres advisory lock, like the recurring worker. It claims each goal (`notified_at`) before sending and releases the claim if the send fails. For each goal whose window has ended in the Personal household's zone, that is `met`, has `notifiedAt` null, whose owner has `goalEmailsEnabled` and a confirmed email, and whose `windowEnd` is at most 7 days ago (so switching the toggle on doesn't mail old goals), it sends one congratulation through `IEmailSender` and stamps `notifiedAt`. Missed goals get nothing. Emailing never stamps `celebratedAt`.

**Schema**: table `goals (id, user_id → users, cadence, window_start, window_end, limit_cents, reward_name, reward_cents, celebrated_at, notified_at, created_at, updated_at)`, unique `(user_id, cadence, window_start)`, check `limit_cents > 0 AND reward_cents >= 0 AND reward_cents < limit_cents AND window_end > window_start`. Column `goal_emails_enabled boolean not null default false` on the profile.
