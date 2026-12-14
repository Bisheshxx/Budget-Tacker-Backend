# Frontend handoff: Goals (spending limits with a Reward)

For the frontend repo (`../Budget-tracker`). This file is self-contained: everything needed to build and test the feature is here. The API side is done and tested (`docs/endpoints.md` section 16, migration `AddGoals`). The reasons behind it are in `../Budget-tracker/docs/adr/0015-goals.md`, and the vocabulary (Goal, Goal Window, Reward) is in `../Budget-tracker/CONTEXT.md`.

Keep the UI plain for now. The visual design comes later. What matters is the data layer, the dialog and the flows below.

## What it is

A user sets a **Goal** for a window: "keep my spending under $600 this month, and if there's at least $20 to spare, I buy myself a Beer". The **Reward** is the Beer ($20).

- **Cadences:** monthly, half-yearly, yearly. There's no weekly cadence.
- **Windows are chosen by the server**, built from the Personal household's Period:
  - monthly = the current Period;
  - half-yearly = six Periods starting with the one that contains 1 Jan or 1 Jul;
  - yearly = twelve Periods starting with the one that contains 1 Jan.

  Every window fits exactly inside the larger ones.
- **One goal per cadence per window**, for the current window only. A goal covers the whole window, including spending from before it was created. It doesn't roll forward to the next window.
- **Met** = expenses in the window ≤ limit − reward. Only expenses count, income is ignored, and recurring auto-posts are included.
- **Goals belong to the user, not to a group.** They always measure the user's **Personal household**, whatever household is active in the header. Group spending never counts.
- **The result is live.** It's recomputed on every read. If the user later adds an expense dated inside a closed window, a met goal can turn into a missed one. That's intended: the app trusts what the user enters.
- **Everything is editable at any time** (limit, reward name, reward amount), and a goal can be deleted at any time. The server never checks whether goals fit together.
- **Buying the reward is an ordinary expense.** It isn't linked to the goal and nothing tracks whether it was bought. It counts in whatever month, half-year and year it falls in, which is how one goal's reward eats into the larger goals.
- **Congratulations only.** There's a dialog (once per goal, on any device) and an opt-in email. Missed goals get no message.

## What to build

### 1. Data layer

- **Port:** `src/data/goals/IGoalRepository.ts`, with the API implementation `api-goals-repository.ts` and an `index.ts`. The Supabase data source has no goals: make every method reject, as the OAuth consent port does.
- **Domain types:** `src/features/goals/types.ts` (ADR 0004: domain types in the feature, ports in `src/data`).
- **Feature module:** `src/features/goals/`, with a service, hooks and components.
- **Regenerate the types:** run `pnpm api:types` and commit `schema.d.ts` together with the adapter.

```ts
export type GoalCadence = 'monthly' | 'half-yearly' | 'yearly'
export type GoalStatus = 'active' | 'met' | 'missed'

export interface Goal {
  id: string
  cadence: GoalCadence
  windowStart: string        // 'YYYY-MM-DD', inclusive
  windowEnd: string          // 'YYYY-MM-DD', exclusive (the next window's start)
  limitCents: number
  rewardName: string
  rewardCents: number
  currency: string           // the Personal household's currency, at read time
  spentCents: number         // live: expenses in the Personal household inside the window
  status: GoalStatus         // active until windowEnd, then met or missed (live)
  celebratedAt: string | null
  createdAt: string
  updatedAt: string
}

export interface CurrentGoalWindow {
  cadence: GoalCadence
  windowStart: string
  windowEnd: string
  goal: Goal | null
}

export interface GoalTerms {
  limitCents: number
  rewardName: string
  rewardCents: number
}

export interface IGoalRepository {
  listCurrent: () => Promise<CurrentGoalWindow[]>                       // GET  /v1/goals/current
  listPage: (cursor?: string) => Promise<{ items: Goal[]; nextCursor: string | null }> // GET /v1/goals
  create: (cadence: GoalCadence, terms: GoalTerms) => Promise<Goal>     // POST /v1/goals
  update: (id: string, terms: GoalTerms) => Promise<Goal>               // PATCH /v1/goals/{id}
  remove: (id: string) => Promise<void>                                 // DELETE /v1/goals/{id}
  listPendingCelebrations: () => Promise<Goal[]>                        // GET  /v1/goals/pending-celebrations
  markCelebrated: (ids: string[]) => Promise<void>                      // POST /v1/goals/celebrations
}
```

`spentCents` is a JSON integer that can exceed 32 bits in theory. The OpenAPI type may show `number | string`, the same quirk as elsewhere. Narrow it to `number` in the adapter, as the reports adapter does.

**Profile:** `UserProfile` gains `goalEmailsEnabled: boolean`, and `ProfileUpdate` gains an **optional** `goalEmailsEnabled?: boolean` (leave it out and nothing changes).

### 2. Goals screen (route `src/routes/_authed/goals.tsx`, linked from the nav)

The congratulation email links to `{frontend}/goals`, so the route must be `/goals`.

- **Current goals:** `listCurrent()` always returns three rows (monthly, half-yearly, yearly), each with its window dates.
  - With a goal: show the reward name, limit, spent, and "left before the reward is out of reach" = `limitCents − rewardCents − spentCents` (it can go negative). Add Edit and Delete.
  - With no goal: show a "Set a goal" form (limit, reward name, reward amount).
- **History:** `listPage()`, newest window first, with infinite scroll on `nextCursor`. Show each goal's window, status (`met` / `missed` / `active`) and amounts.
- **"Add reward expense"** button on every goal whose `status === 'met'`, in the current list and in the history. See section 5.
- **Repeat last goal:** when a cadence has no current goal, offer to prefill the form from the newest goal of the same cadence in the history. This is client-side only.
- **Ignore the household picker.** Show amounts in `goal.currency`, and show the window dates as an inclusive range: `windowStart` to the day before `windowEnd`.

### 3. Fit warning (client-side, never blocks)

Before saving a goal (create or edit), compare its limit with the other current goals:

- monthly limit × 6 > half-yearly limit
- half-yearly limit × 2 > yearly limit
- monthly limit × 12 > yearly limit

If any check is true for goals that exist, show a warning such as *"Your monthly goals add up to more than your yearly one."* with **Save anyway** and **Change**. **Save anyway** sends the request unchanged. The server never rejects goals that don't fit, on purpose: the user may have money coming in from elsewhere.

### 4. The congratulation dialog (the main ask)

- **When:** on app load, inside the `_authed` layout, once the user is onboarded. Call `listPendingCelebrations()`. It returns goals whose window has ended, that are met right now, and whose dialog hasn't been dismissed. Also refetch it after the goals queries are invalidated (section 6).
- **One dialog for all of them.** At the end of the year's last Period the monthly, half-yearly and yearly windows all close together, so list every pending goal in a single dialog.
- **Copy (plain for now):**

  > 🎉 **You met your goal!**
  > You kept your monthly spending under **$600.00**, with **$60.00** to spare for **Beer** ($20.00).

  Spare = `limitCents − spentCents`. Use `goal.currency` for formatting. Build the cadence word from `cadence` ("monthly" / "half-yearly" / "yearly").
- **Actions:**
  - **Add reward expense** (one per goal): see section 5. It does **not** dismiss the dialog by itself.
  - **Close** (or a "Nice!" button): calls `markCelebrated(allIdsShown)` and closes the dialog. After that it never shows those goals again, on any device. Repeating the call is harmless.
- **The dialog creates nothing and changes nothing** apart from that "seen" stamp.
- A goal that was celebrated and later turns `missed` (a late expense) gets no follow-up. It just shows `missed` in the history.

### 5. "Add reward expense"

This opens the **normal add-transaction form**, prefilled with:

| Field | Value |
| --- | --- |
| Household | the user's **Personal household** (even if a group is active) |
| Type | expense |
| Amount | `rewardCents` |
| Note | `rewardName` |
| Date | today (Personal household zone) |
| Category | empty: the user picks |

The user can change anything and saves it with the usual `POST /v1/households/{personalId}/transactions`. Nothing links the transaction to the goal, and the button stays available afterwards (nothing tracks whether it was used).

### 6. Refreshing

There's no realtime event for goals: the SSE feed is per household, and goals belong to the user. Invalidate the goals queries (`current`, `page`, `pending-celebrations`) when:

- a transaction in the **Personal household** is created, edited or deleted (including from this form);
- a `household.changed` hint for the Personal household lists `transactions` (recurring auto-posts arrive this way);
- the Personal household's Period day or currency changes (Settings or Onboarding).

Add the keys to `#/shared/lib/query-keys`.

### 7. Settings: the email switch

Add a switch labelled **"Email me when I meet a goal"**, bound to `profile.goalEmailsEnabled`. It's **off by default**. To save it, send `goalEmailsEnabled` along with the usual `PATCH /v1/profile` body. When the switch is on, the server emails the user once per met goal, within about an hour after the window ends in the Personal household's zone. Goals that ended more than 7 days before the switch was turned on are never emailed. Missed goals never get an email.

## API contract

Every endpoint needs the usual bearer token. None has a household in the path.

### `GET /v1/goals/current` → `200 CurrentGoalWindow[]`

```json
[
  { "cadence": "monthly",     "windowStart": "2026-11-01", "windowEnd": "2026-12-01", "goal": { "...": "Goal" } },
  { "cadence": "half-yearly", "windowStart": "2026-07-01", "windowEnd": "2027-01-01", "goal": null },
  { "cadence": "yearly",      "windowStart": "2026-01-01", "windowEnd": "2027-01-01", "goal": null }
]
```

### `GET /v1/goals?limit=&cursor=` → `200 { items: Goal[], nextCursor }`

The usual paging: `limit` is 1–200 (default 50) and `cursor` is opaque. Newest window first.

### `POST /v1/goals` → `201 Goal` (Location `/v1/goals/{id}`)

Send `Idempotency-Key` as on other creates.

```json
{ "cadence": "monthly", "limitCents": 60000, "rewardName": "Beer", "rewardCents": 2000 }
```

```json
{
  "id": "0196f0c2-...",
  "cadence": "monthly",
  "windowStart": "2026-11-01",
  "windowEnd": "2026-12-01",
  "limitCents": 60000,
  "rewardName": "Beer",
  "rewardCents": 2000,
  "currency": "NZD",
  "spentCents": 31500,
  "status": "active",
  "celebratedAt": null,
  "createdAt": "2026-11-17T00:00:00+00:00",
  "updatedAt": "2026-11-17T00:00:00+00:00"
}
```

The server picks the window: always the current one for that cadence.

### `PATCH /v1/goals/{id}` → `200 Goal`

```json
{ "limitCents": 90000, "rewardName": "Headphones", "rewardCents": 15000 }
```

Send all three fields. The cadence and window never change.

### `DELETE /v1/goals/{id}` → `204`

Deleting frees the slot, so a new goal can be set for that window.

### `GET /v1/goals/pending-celebrations` → `200 Goal[]`

Every item has `status: "met"` and `celebratedAt: null`. Oldest window end first.

### `POST /v1/goals/celebrations` → `204`

```json
{ "goalIds": ["0196f0c2-...", "0196f0c3-..."] }
```

Send 1–20 ids. Ids that aren't the user's, or are already stamped, are ignored.

### Errors

All are `application/problem+json`. The existing status → `DataError` mapping already covers them.

| Status | `code` | When | UI |
| --- | --- | --- | --- |
| 409 | `goal.already-exists` | A goal already exists for that cadence and window (e.g. a second tab) | Refetch `current`; show "You already have a goal for this window." |
| 404 | `goal.not-found` | Edit or delete of a goal that's gone (deleted elsewhere) or isn't the user's | Refetch and close the form |
| 422 | `validation.failed` | `limitCents` ≤ 0, `rewardCents` < 0 or ≥ `limitCents`, `rewardName` blank or over 80 characters, empty `goalIds` | Field errors from `errors` |
| 422 | `request.invalid-cursor` | Stale cursor | Restart the history from the first page |
| 422 | `request.too-many-ids` | More than 20 ids in `celebrations` | Send them in batches (normally never more than 3) |
| 400 | `request.malformed` | Unknown `cadence` (e.g. `"weekly"`) | A bug: the form should only offer the three cadences |

Validate the same rules client-side in `src/features/goals/schema.ts` (zod), so the form catches them first.

## Local testing

1. API: `docker compose up -d db`, then apply the new migration once: `dotnet ef database update -p src/BudgetTracker.Infrastructure -s src/BudgetTracker.Api`. Then run `dotnet run --project src/BudgetTracker.Api --launch-profile http` (http://localhost:5222). Scalar at `/scalar` lists the Goals endpoints.
2. **Seeing the dialog without waiting a month:** the API only creates goals for the current window, so insert one with past window dates directly in the local database. It's met if your Personal household's October expenses are at most $580:

   ```sql
   INSERT INTO goals (id, user_id, cadence, window_start, window_end, limit_cents, reward_name, reward_cents, created_at, updated_at)
   VALUES (gen_random_uuid(), '<your user id>', 'monthly', '2026-10-01', '2026-11-01', 60000, 'Beer', 2000, now(), now());
   ```

3. **Email:** with `Email:Sender` set to `file` (or `smtp`), switch the setting on and wait for the hourly sweep. The sweep runs once at startup, so restarting the API sends straight away for a goal that ended in the last 7 days.

## Done when

- The goals screen shows the three current windows, creates, edits and deletes goals, and pages the history.
- The fit warning appears with **Save anyway**, and saving works either way.
- After a met window ends, the dialog lists every newly met goal once. Closing it calls `markCelebrated`, and it doesn't come back after a reload or on another device.
- **Add reward expense** opens the prefilled form on the Personal household, from the dialog and from met goals in the list.
- The settings switch saves `goalEmailsEnabled` and shows the saved value after a reload.
- Goal screens don't change when the active household changes.
- Port tests for the adapter (status and error mapping) and a component test for the dialog (lists several goals; Close calls `markCelebrated` with all their ids).

## Not in scope

- A dialog or email for missed goals.
- Linking the reward expense to the goal ("reward claimed").
- Weekly goals, goals for future windows, goals on group households.
- Server-side checks that goals fit together.
- Realtime updates for goals.
