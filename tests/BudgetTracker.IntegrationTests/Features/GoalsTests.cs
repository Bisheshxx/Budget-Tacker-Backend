using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BudgetTracker.Infrastructure.Goals;
using BudgetTracker.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static BudgetTracker.IntegrationTests.Infrastructure.TestUsers;

namespace BudgetTracker.IntegrationTests.Features;

/// <summary>
/// Goals (docs/endpoints.md section 16). The pinned clock is 2026-11-17 13:00 in Auckland (every test user's zone),
/// and a new Personal household has Period day 1, so the current windows are November 2026, Jul-Dec 2026 and 2026.
/// </summary>
public class GoalsTests(TestHost host)
{
    private readonly ApiFactory _api = host.Factory;

    private static object Goal(string cadence = "monthly", int limitCents = 60_000, string rewardName = "Beer", int rewardCents = 2_000) =>
        new { cadence, limitCents, rewardName, rewardCents };

    private static async Task<JsonElement> CreateGoal(TestUser user, string cadence = "monthly", int limitCents = 60_000, int rewardCents = 2_000)
    {
        var response = await user.Client.PostAsJsonAsync("/v1/goals", Goal(cadence, limitCents, rewardCents: rewardCents), Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.JsonAsync();
    }

    private static async Task Spend(TestUser user, Guid householdId, int amountCents, string date, string type = "expense")
    {
        var response = await user.Client.PostAsJsonAsync($"/v1/households/{householdId}/transactions", new { categoryId = (Guid?)null, type, amountCents, note = (string?)null, transactionDate = date }, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private static async Task<JsonElement> Current(TestUser user, string cadence) =>
        (await user.Client.GetFromJsonAsync<JsonElement>("/v1/goals/current", Ct)).EnumerateArray()
            .Single(w => w.GetProperty("cadence").GetString() == cadence);

    private static async Task<JsonElement[]> Pending(TestUser user) =>
        [.. (await user.Client.GetFromJsonAsync<JsonElement>("/v1/goals/pending-celebrations", Ct)).EnumerateArray()];

    /// <summary>A host with its own clock (same database), so moving time never affects other tests.</summary>
    private ApiFactory OwnClock() => host.CreateFactory(new Dictionary<string, string>());

    // ---- current windows and create ---------------------------------------------

    [Fact]
    public async Task Current_always_lists_the_three_windows_with_no_goal_yet()
    {
        var user = await CreateAsync(_api);

        var windows = (await user.Client.GetFromJsonAsync<JsonElement>("/v1/goals/current", Ct)).EnumerateArray()
            .Select(w => (w.GetProperty("cadence").GetString(), w.GetProperty("windowStart").GetString(), w.GetProperty("windowEnd").GetString(), w.GetProperty("goal").ValueKind))
            .ToList();

        Assert.Equal(
            [
                ("monthly", "2026-11-01", "2026-12-01", JsonValueKind.Null),
                ("half-yearly", "2026-07-01", "2027-01-01", JsonValueKind.Null),
                ("yearly", "2026-01-01", "2027-01-01", JsonValueKind.Null),
            ],
            windows);
    }

    [Fact]
    public async Task Create_takes_the_current_window_and_counts_only_personal_expenses_inside_it()
    {
        var user = await CreateAsync(_api);
        var group = await user.CreateGroupAsync();
        await Spend(user, user.PersonalHouseholdId, 30_000, "2026-11-05");
        await Spend(user, user.PersonalHouseholdId, 1_500, "2026-11-30");
        await Spend(user, user.PersonalHouseholdId, 99_000, "2026-11-06", "income");   // income is ignored
        await Spend(user, user.PersonalHouseholdId, 77_700, "2026-10-31");             // before the window
        await Spend(user, user.PersonalHouseholdId, 66_600, "2026-12-01");             // the end is exclusive
        await Spend(user, group, 55_500, "2026-11-10");                                // groups never count

        var response = await user.Client.PostAsJsonAsync("/v1/goals", Goal(rewardName: "  Beer "), Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var goal = await response.JsonAsync();
        Assert.Equal($"/v1/goals/{goal.GetProperty("id").GetGuid()}", response.Headers.Location?.OriginalString);
        Assert.Equal("monthly", goal.GetProperty("cadence").GetString());
        Assert.Equal("2026-11-01", goal.GetProperty("windowStart").GetString());
        Assert.Equal("2026-12-01", goal.GetProperty("windowEnd").GetString());
        Assert.Equal("Beer", goal.GetProperty("rewardName").GetString());
        Assert.Equal(31_500, goal.GetProperty("spentCents").GetInt64());
        Assert.Equal("USD", goal.GetProperty("currency").GetString());
        Assert.Equal("active", goal.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, goal.GetProperty("celebratedAt").ValueKind);

        var current = await Current(user, "monthly");
        Assert.Equal(goal.GetProperty("id").GetGuid(), current.GetProperty("goal").GetProperty("id").GetGuid());
        Assert.Equal(31_500, current.GetProperty("goal").GetProperty("spentCents").GetInt64());
    }

    [Fact]
    public async Task One_goal_per_cadence_per_window_and_deleting_frees_the_slot()
    {
        var user = await CreateAsync(_api);
        var first = await CreateGoal(user);
        await CreateGoal(user, "half-yearly", 300_000);
        await CreateGoal(user, "yearly", 600_000);

        await (await user.Client.PostAsJsonAsync("/v1/goals", Goal(limitCents: 1_000_000), Ct))
            .AssertProblemAsync(HttpStatusCode.Conflict, "goal.already-exists");

        var deleted = await user.Client.DeleteAsync($"/v1/goals/{first.GetProperty("id").GetGuid()}", Ct);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        await CreateGoal(user, limitCents: 1_000_000);
    }

    [Fact]
    public async Task Goals_belong_to_one_user_not_to_their_groups()
    {
        var user = await CreateAsync(_api);
        var friend = await CreateAsync(_api);
        var group = await user.CreateGroupAsync();
        await user.JoinAsync(group, friend);
        await CreateGoal(user);

        await CreateGoal(friend);
        var page = await friend.Client.GetFromJsonAsync<JsonElement>("/v1/goals", Ct);
        Assert.Single(page.GetProperty("items").EnumerateArray());
    }

    [Theory]
    [InlineData("monthly", 0, "Beer", 0)]
    [InlineData("monthly", 60_000, "Beer", 60_000)]
    [InlineData("monthly", 60_000, "Beer", -1)]
    [InlineData("monthly", 60_000, " ", 2_000)]
    public async Task Create_validates_each_goal_on_its_own(string cadence, int limitCents, string rewardName, int rewardCents)
    {
        var user = await CreateAsync(_api);

        var response = await user.Client.PostAsJsonAsync("/v1/goals", Goal(cadence, limitCents, rewardName, rewardCents), Ct);

        await response.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "validation.failed");
    }

    [Fact]
    public async Task There_is_no_weekly_cadence()
    {
        var user = await CreateAsync(_api);

        var response = await user.Client.PostAsJsonAsync("/v1/goals", Goal("weekly"), Ct);

        // An unknown enum value can't be read at all, so it is malformed JSON, as everywhere else in the API.
        await response.AssertProblemAsync(HttpStatusCode.BadRequest, "request.malformed");
    }

    [Fact]
    public async Task Goals_that_do_not_fit_together_are_still_accepted()
    {
        var user = await CreateAsync(_api);

        await CreateGoal(user, "monthly", 500_000);
        await CreateGoal(user, "yearly", 100_000);   // smaller than one month: the user's call (ADR 0015)
    }

    [Fact]
    public async Task A_long_reward_name_is_rejected()
    {
        var user = await CreateAsync(_api);
        var response = await user.Client.PostAsJsonAsync("/v1/goals", Goal(rewardName: new string('x', 81)), Ct);
        await response.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "validation.failed");
    }

    // ---- update and history -----------------------------------------------------

    [Fact]
    public async Task Update_changes_the_terms_but_never_the_window()
    {
        var user = await CreateAsync(_api);
        var goal = await CreateGoal(user);
        var id = goal.GetProperty("id").GetGuid();

        var response = await user.Client.PatchAsJsonAsync($"/v1/goals/{id}", new { limitCents = 90_000, rewardName = "Headphones", rewardCents = 15_000, cadence = "yearly" }, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await response.JsonAsync();
        Assert.Equal(90_000, updated.GetProperty("limitCents").GetInt32());
        Assert.Equal("Headphones", updated.GetProperty("rewardName").GetString());
        Assert.Equal(15_000, updated.GetProperty("rewardCents").GetInt32());
        Assert.Equal("monthly", updated.GetProperty("cadence").GetString());
        Assert.Equal("2026-11-01", updated.GetProperty("windowStart").GetString());

        var invalid = await user.Client.PatchAsJsonAsync($"/v1/goals/{id}", new { limitCents = 100, rewardName = "x", rewardCents = 100 }, Ct);
        await invalid.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "validation.failed");

        var missing = await user.Client.PatchAsJsonAsync($"/v1/goals/{Guid.NewGuid()}", new { limitCents = 100, rewardName = "x", rewardCents = 0 }, Ct);
        await missing.AssertProblemAsync(HttpStatusCode.NotFound, "goal.not-found");
        await (await user.Client.DeleteAsync($"/v1/goals/{Guid.NewGuid()}", Ct)).AssertProblemAsync(HttpStatusCode.NotFound, "goal.not-found");
    }

    [Fact]
    public async Task The_history_pages_newest_window_first()
    {
        var user = await CreateAsync(_api);
        await CreateGoal(user, "yearly", 600_000);       // starts 2026-01-01
        await CreateGoal(user, "half-yearly", 300_000);  // starts 2026-07-01
        await CreateGoal(user, "monthly");               // starts 2026-11-01

        var first = await user.Client.GetFromJsonAsync<JsonElement>("/v1/goals?limit=2", Ct);
        var second = await user.Client.GetFromJsonAsync<JsonElement>($"/v1/goals?limit=2&cursor={first.GetProperty("nextCursor").GetString()}", Ct);

        Assert.Equal(["monthly", "half-yearly"], first.GetProperty("items").EnumerateArray().Select(g => g.GetProperty("cadence").GetString()));
        Assert.Equal(["yearly"], second.GetProperty("items").EnumerateArray().Select(g => g.GetProperty("cadence").GetString()));
        Assert.Equal(JsonValueKind.Null, second.GetProperty("nextCursor").ValueKind);

        var bad = await user.Client.GetAsync("/v1/goals?cursor=not-a-cursor", Ct);
        await bad.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "request.invalid-cursor");
    }

    // ---- judging and celebrating ----------------------------------------------------

    [Fact]
    public async Task A_met_goal_is_offered_once_its_window_ends_and_dismissing_stops_it()
    {
        var api = OwnClock();
        await using var _ = api;
        var user = await CreateAsync(api);
        await Spend(user, user.PersonalHouseholdId, 50_000, "2026-11-10");
        var goal = await CreateGoal(user);
        var id = goal.GetProperty("id").GetGuid();

        Assert.Empty(await Pending(user));   // the window is still running

        await api.AdvanceAsync(TimeSpan.FromDays(15), user);   // 2026-12-02 in Auckland

        var pending = Assert.Single(await Pending(user));
        Assert.Equal(id, pending.GetProperty("id").GetGuid());
        Assert.Equal("met", pending.GetProperty("status").GetString());
        Assert.Equal(50_000, pending.GetProperty("spentCents").GetInt64());

        // The new month has started: the current monthly window is December, with no goal yet.
        var december = await Current(user, "monthly");
        Assert.Equal("2026-12-01", december.GetProperty("windowStart").GetString());
        Assert.Equal(JsonValueKind.Null, december.GetProperty("goal").ValueKind);

        var celebrated = await user.Client.PostAsJsonAsync("/v1/goals/celebrations", new { goalIds = new[] { id } }, Ct);
        Assert.Equal(HttpStatusCode.NoContent, celebrated.StatusCode);
        Assert.Empty(await Pending(user));

        // Repeating is harmless and keeps the first stamp.
        var stamped = (await user.Client.GetFromJsonAsync<JsonElement>("/v1/goals", Ct)).GetProperty("items")[0].GetProperty("celebratedAt").GetDateTimeOffset();
        Assert.Equal(HttpStatusCode.NoContent, (await user.Client.PostAsJsonAsync("/v1/goals/celebrations", new { goalIds = new[] { id } }, Ct)).StatusCode);
        Assert.Equal(stamped, (await user.Client.GetFromJsonAsync<JsonElement>("/v1/goals", Ct)).GetProperty("items")[0].GetProperty("celebratedAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task The_result_is_live_so_a_late_expense_turns_met_into_missed()
    {
        var api = OwnClock();
        await using var _ = api;
        var user = await CreateAsync(api);
        await Spend(user, user.PersonalHouseholdId, 57_000, "2026-11-10");
        await CreateGoal(user);
        await api.AdvanceAsync(TimeSpan.FromDays(15), user);
        Assert.Single(await Pending(user));

        await Spend(user, user.PersonalHouseholdId, 1_001, "2026-11-28");   // 58,001: one cent short of the reward

        Assert.Empty(await Pending(user));
        var goal = (await user.Client.GetFromJsonAsync<JsonElement>("/v1/goals", Ct)).GetProperty("items")[0];
        Assert.Equal("missed", goal.GetProperty("status").GetString());
        Assert.Equal(58_001, goal.GetProperty("spentCents").GetInt64());
    }

    [Fact]
    public async Task A_missed_goal_is_never_offered()
    {
        var api = OwnClock();
        await using var _ = api;
        var user = await CreateAsync(api);
        await Spend(user, user.PersonalHouseholdId, 70_000, "2026-11-10");
        await CreateGoal(user);

        await api.AdvanceAsync(TimeSpan.FromDays(15), user);

        Assert.Empty(await Pending(user));
    }

    [Fact]
    public async Task Celebrating_ignores_other_users_goals_and_limits_the_batch()
    {
        var api = OwnClock();
        await using var _ = api;
        var user = await CreateAsync(api);
        var other = await CreateAsync(api);
        var theirs = await CreateGoal(other);
        await api.AdvanceAsync(TimeSpan.FromDays(15), user, other);

        var response = await user.Client.PostAsJsonAsync("/v1/goals/celebrations", new { goalIds = new[] { theirs.GetProperty("id").GetGuid() } }, Ct);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Single(await Pending(other));

        var tooMany = await user.Client.PostAsJsonAsync("/v1/goals/celebrations", new { goalIds = Enumerable.Range(0, 21).Select(_ => Guid.NewGuid()) }, Ct);
        await tooMany.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "request.too-many-ids");

        var empty = await user.Client.PostAsJsonAsync("/v1/goals/celebrations", new { goalIds = Array.Empty<Guid>() }, Ct);
        await empty.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "validation.failed");
    }

    // ---- the opt-in email -------------------------------------------------------------

    private static async Task OptIn(TestUser user, bool enabled = true)
    {
        var profile = await user.Client.GetFromJsonAsync<JsonElement>("/v1/profile", Ct);
        var response = await user.Client.PatchAsJsonAsync("/v1/profile", new
        {
            displayName = (string?)null,
            currency = profile.GetProperty("currency").GetString(),
            budgetPeriodStartDay = profile.GetProperty("budgetPeriodStartDay").GetInt32(),
            monthlyBudgetTargetCents = 0,
            onboardingCompletedAt = (DateTimeOffset?)null,
            goalEmailsEnabled = enabled,
        }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static List<BudgetTracker.Application.Abstractions.EmailMessage> GoalEmails(ApiFactory api, TestUser user) =>
        api.Emails.To(user.Email).Where(m => m.Subject.Contains("goal", StringComparison.Ordinal)).ToList();

    [Fact]
    public async Task The_sweep_emails_opted_in_users_once_for_each_met_goal()
    {
        // Its own database: the sweep looks at every user's goals.
        var api = await host.CreateIsolatedFactoryAsync();
        await using var _ = api;
        var optedIn = await CreateAsync(api);
        var optedOut = await CreateAsync(api);
        var missed = await CreateAsync(api);
        await OptIn(optedIn);
        await OptIn(missed);
        foreach (var user in new[] { optedIn, optedOut, missed })
        {
            await CreateGoal(user);
        }

        await Spend(optedIn, optedIn.PersonalHouseholdId, 54_000, "2026-11-10");
        await Spend(missed, missed.PersonalHouseholdId, 59_000, "2026-11-10");
        var worker = api.Services.GetRequiredService<GoalCongratulationWorker>();

        Assert.Equal(0, await worker.SweepAsync(Ct));   // windows still running

        await api.AdvanceAsync(TimeSpan.FromDays(15), optedIn);
        Assert.Equal(1, await worker.SweepAsync(Ct));
        Assert.Equal(0, await worker.SweepAsync(Ct));   // never twice

        var email = Assert.Single(GoalEmails(api, optedIn));
        Assert.Equal("You met your monthly goal", email.Subject);
        Assert.Contains("you spent USD 540.00, under your USD 600.00 limit with USD 60.00 to spare", email.TextBody, StringComparison.Ordinal);
        Assert.Contains("Beer (USD 20.00)", email.TextBody, StringComparison.Ordinal);
        Assert.Contains($"{ApiFactory.AllowedOrigin}/goals", email.TextBody, StringComparison.Ordinal);
        Assert.Empty(GoalEmails(api, optedOut));
        Assert.Empty(GoalEmails(api, missed));

        // Emailing doesn't dismiss the dialog.
        Assert.Single(await Pending(optedIn));
    }

    [Fact]
    public async Task The_sweep_skips_goals_that_ended_more_than_a_week_ago()
    {
        var api = await host.CreateIsolatedFactoryAsync();
        await using var _ = api;
        var user = await CreateAsync(api);
        await CreateGoal(user);

        await api.AdvanceAsync(TimeSpan.FromDays(30), user);   // November ended 16 days ago
        await OptIn(user);

        Assert.Equal(0, await api.Services.GetRequiredService<GoalCongratulationWorker>().SweepAsync(Ct));
        Assert.Empty(GoalEmails(api, user));
    }
}
