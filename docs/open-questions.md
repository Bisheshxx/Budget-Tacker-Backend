# Open questions

## Answered (2026-11-17)

| Q | Answer |
| --- | --- |
| Q1 Hosting | Decide later. Build host-neutral as a container; the host must keep one instance always running. |
| Q2 Database | Local Docker Postgres now, Testcontainers for tests. Pick the managed instance with the host. |
| Q3 Email confirmation | **Yes, in v1.** (Differs from my recommendation.) |
| Q4 Password reset | **Yes, in v1.** (Differs from my recommendation.) |
| Q5 Google cookies | Allow only transient correlation cookies scoped to `/v1/auth/google`. |
| Q6 Profile id | Same GUID as the user id. |
| Q7 Cursors | Change the frontend ports to opaque cursors and `{ items, nextCursor }`. |
| Q8 Auto-posted entries | **Supabase rules as-is**: no author, so Admin or the toggles only. Contributors cannot undo by default. (Differs from my recommendation.) |
| Q9 Template permissions | Follow the handoff (creator, Admin, or toggle). |
| Q10 Reconcile endpoint | **Any member.** (Differs from my recommendation.) |
| Q11 Profile fields | Store on the Personal household and project through `/v1/profile`. |
| Q12 Realtime auth | `fetch` streaming with the bearer token. |

## Still open

**Q13 provider chosen (2026-12-06): Gmail SMTP** (`smtp.gmail.com:587`, STARTTLS, app password, MailKit), behind `IEmailSender`. **Wired 2026-12-06** (`SmtpEmailSender`, Development uses it). Still needed for production: the production frontend base URL and the same settings as environment variables.

**Q13. Email provider and sender (new, caused by Q3 and Q4).** Confirmation and reset need real email delivery, and you have no host yet.
Recommendation: build against `IEmailSender` with a log sender for development and an in-memory one for tests, and pick the provider (Resend, Postmark, SES, or SMTP) when you pick the host. Needs from you before real delivery: the provider, a sender domain you control, and the frontend base URL for the email links. Until then email flows are fully testable but nothing is delivered. Say if you want a provider chosen now.

Below is the original list, kept for the reasoning behind each answer.

---

Each has a recommendation. "Yes to all" is a valid answer. Q1 to Q4 are the open items from handoff section 8 and the email question; Q5 to Q12 came up while reading the ports and the Supabase rules.

## From the handoff

**Q1. Hosting.** Where does the API run?
Recommendation: one container (built with the .NET SDK's container publish, no Dockerfile) on any host that keeps **at least one instance always running**. The hourly sweep lives inside the process, so scale-to-zero hosting (Container Apps at 0 replicas, serverless) would silently stop auto-posting. Pick the host by what you already pay for or know; the code is host-neutral. If you have no preference: Azure Container Apps with min replicas 1, or Fly.io / Railway for lower cost. If we ever run 2+ instances the advisory lock already keeps the sweep single-writer.

**Q2. Database: managed Postgres or local for now?**
Recommendation: **local Docker Postgres for development and Testcontainers for tests now; choose the managed instance when you pick the host (Q1)**, in the same region as the API. Reason: nothing needs a managed database until there is something deployed, the connection string is configuration, and the choice usually follows the host (Azure Database for PostgreSQL, Neon, Fly Postgres). It is Postgres 17 either way. Staying on Supabase's Postgres is off the table because Supabase is being dropped completely.

**Q3. Email confirmation in v1?**
Recommendation: **no**. It needs an email provider and a sender domain, and the current `signUp` port already allows returning a session immediately. The code keeps an `IEmailSender` seam and the `202 confirmationRequired` path is documented so it can be switched on later. Risk you accept: anyone can register with an email they do not own. Fine for a personal and friends app, not for a public launch.

**Q4. Password reset in v1?**
Recommendation: **not in the first release, but before anyone besides you relies on it**. It shares the email-provider dependency with Q3, and there is no reset screen in the frontend today. Google sign-in users are unaffected. If you want it in v1, I will add `forgot-password` and `reset-password` and you add the two screens, and Q3 should then become "yes" too.

## From reading the ports and rules

**Q5. Google sign-in and "no cookies".** ASP.NET's Google handler sets short-lived **correlation/nonce cookies** on the API host during the redirect round trip (CSRF protection for the login). They are not auth cookies and carry no session.
Recommendation: **allow exactly these transient cookies**, scoped to `/v1/auth/google`, HttpOnly, deleted at the callback, and keep "no auth cookies" as the rule (I will add a test that no *session* cookie is ever set). The alternative is a hand-rolled OAuth code flow with state and PKCE stored in the database; it is strictly cookie-free but means owning more security code. Tell me if "no cookies" is meant literally.

**Q6. Profile id vs user id.** The frontend has both `UserProfile.id` and `authUserId`.
Recommendation: **make them the same GUID** (fresh database, so no remapping). It removes a lookup on every request, and `createdBy`, member ids and the JWT `sub` all become the same value. The API still returns both fields.

**Q7. Cursor pagination vs the current ports.** The ports pass transparent cursors (`{ transactionDate, id }`) and return bare arrays, so an adapter cannot build an opaque cursor.
Recommendation: change `listPage` and `listAvailablePage` to take `cursor?: string` and return `{ items, nextCursor }` (frontend change, listed in `endpoints.md` section 10). The alternative, a documented cursor format, defeats the point of opaque.

**Q8. Who may edit, delete or undo an auto-posted entry?** Auto-posted rows have `createdBy = null`. Under the Supabase rules a Contributor can edit them only if "edit others" is on, and delete only if "delete others" is on (default **off**). That means by default a Contributor **cannot Undo** a posted recurring entry.
Recommendation: treat the **template's creator as the author** of its auto-posted entries for permission purposes (Admin and the toggles still apply). The person who set up the rent template can undo or fix rent; others need the toggles.

**Q9. Who may change a recurring template?** The handoff (section 10.6) says own template always, others' per the toggles. The Supabase policy actually let any member manage any template.
Recommendation: follow the handoff (stricter, consistent with transactions). Say if the looser behaviour was intended.

**Q10. The repair endpoint `POST .../recurring/reconcile`.** The handoff keeps it for repair and tests; the app never calls it.
Recommendation: keep it but make it **Admin-only** (the handoff says "membership required"); it is idempotent and cheap, so abuse is limited, and tests can call the service directly anyway. Alternative: no public endpoint at all.

**Q11. Profile-level currency, Period start day and target.** The port still reads and writes them on the profile; the target model has them on the Household only.
Recommendation: the API stores them on the **Personal household** and projects them through `GET`/`PATCH /v1/profile`, so the frontend keeps working until its contract step removes them. The deprecated budget target stays on the profile.

**Q12. Realtime without cookies.** Browser `EventSource` cannot send an `Authorization` header.
Recommendation: when we reach realtime, stream with `fetch` (for example `@microsoft/fetch-event-source`) using the bearer token, so there is nothing special to authorize. The alternative, a short-lived single-use ticket in the query string, is simpler for `EventSource` but adds a token-in-URL case. Not needed before phase 6; just confirm the direction.

## Defaults I will assume unless you object

- Repo location: `Personal Projects/Budget-tracker-api/` (sibling of the frontend, as the handoff says). It is not a git repository yet; say if you want `git init` and a remote.
- .NET 10 LTS, `.slnx` solution, central package management, nullable and warnings-as-errors.
- UUIDv7 ids, snake_case Postgres naming, FluentValidation, built-in OpenAPI, no MediatR or AutoMapper.
- Idempotency keys only on create endpoints, optional, 24 h retention.
- Dual entry later as an additive `POST /v1/transactions` (multi-household); v1 create is nested under the household.
- Deleting a category that a recurring template still uses is refused with 409 (templates require a category); transactions still fall back to Uncategorized.
- Proposed limits: note 500 chars, display name 80, category name 1..80, `amountCents` 1..2,147,483,647, unpaged lists capped at 5,000 rows, page size max 200.
- Refresh token absolute lifetime 60 days; access token 15 minutes; invite 7 days.
- OpenAPI to TypeScript generator: `openapi-typescript`, run in the frontend repo; a contract test in CI.
- After Q2 is answered I draft the new ADR ("first-party .NET backend with ASP.NET Core Identity") and the ADR 0012 Status update **in the frontend repo**, as the handoff asks. I will not touch the frontend repo until you say so.
