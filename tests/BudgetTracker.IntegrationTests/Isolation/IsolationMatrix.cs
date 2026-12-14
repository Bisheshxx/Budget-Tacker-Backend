using System.Net;
using System.Net.Http.Json;
using BudgetTracker.IntegrationTests.Infrastructure;
using Xunit;
using static BudgetTracker.IntegrationTests.Infrastructure.TestUsers;

namespace BudgetTracker.IntegrationTests.Isolation;

/// <summary>
/// Household A with one of every kind of row, owned by <see cref="Owner"/>, and an <see cref="Outsider"/> who belongs
/// only to their own households. Every case sends the outsider at A's data and expects the not-a-member answer.
/// Built once per test class.
/// </summary>
public sealed class IsolationWorld : IAsyncLifetime
{
    private readonly ApiFactory _api;

    public IsolationWorld(TestHost host) => _api = host.Factory;

    public TestUser Owner { get; private set; } = null!;

    public TestUser Outsider { get; private set; } = null!;

    public Guid HouseholdId { get; private set; }

    public Guid InviteId { get; private set; }

    public Guid CategoryId { get; private set; }

    public Guid TransactionId { get; private set; }

    public Guid RecurringId { get; private set; }

    public Guid OccurrenceId { get; private set; }

    /// <summary>The owner's own goal (goals are user-scoped: the outsider must not see or change it).</summary>
    public Guid GoalId { get; private set; }

    public async ValueTask InitializeAsync()
    {
        Owner = await CreateAsync(_api);
        Outsider = await CreateAsync(_api);
        HouseholdId = await Owner.CreateGroupAsync("A");

        var invite = await Owner.Client.PostAsync($"/v1/households/{HouseholdId}/invites", null, Ct);
        InviteId = (await invite.JsonAsync()).GetProperty("id").GetGuid();

        var category = await Owner.Client.PostAsJsonAsync($"/v1/households/{HouseholdId}/categories", new { name = "Pets", colorHex = "#123456", icon = "dog" }, Ct);
        CategoryId = (await category.JsonAsync()).GetProperty("id").GetGuid();

        var transaction = await Owner.Client.PostAsJsonAsync($"/v1/households/{HouseholdId}/transactions", new { categoryId = CategoryId, type = "expense", amountCents = 500, note = "Food", transactionDate = "2026-11-10" }, Ct);
        TransactionId = (await transaction.JsonAsync()).GetProperty("id").GetGuid();

        // Posts 2026-11-17 inline (13:00 in Auckland on the pinned clock).
        var recurring = await Owner.Client.PostAsJsonAsync($"/v1/households/{HouseholdId}/recurring", new { categoryId = CategoryId, name = "Rent", amountCents = 100, kind = "expense", frequency = "weekly", monthlyRule = (object?)null, firstDueDate = "2026-11-17" }, Ct);
        RecurringId = (await recurring.JsonAsync()).GetProperty("id").GetGuid();
        var occurrences = await Owner.Client.GetFromJsonAsync<System.Text.Json.JsonElement>($"/v1/recurring/occurrences?ids={RecurringId}&start=2026-01-01&end=2027-01-01", Ct);
        OccurrenceId = occurrences.EnumerateArray().Single().GetProperty("id").GetGuid();

        var goal = await Owner.Client.PostAsJsonAsync("/v1/goals", new { cadence = "monthly", limitCents = 60_000, rewardName = "Beer", rewardCents = 2_000 }, Ct);
        GoalId = (await goal.JsonAsync()).GetProperty("id").GetGuid();

    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

/// <summary>One route, one forbidden request, one expected answer.</summary>
public sealed record IsolationCase(
    string Method,
    string Template,
    Func<IsolationWorld, HttpRequestMessage> Build,
    HttpStatusCode Status,
    string? Code)
{
    public string Key => $"{Method} {Template}";

    public override string ToString() => Key;
}

public static class IsolationMatrix
{
    private const HttpStatusCode Forbidden = HttpStatusCode.Forbidden;
    private const HttpStatusCode NotFound = HttpStatusCode.NotFound;
    private const string NotAMember = "household.not-a-member";

    private static HttpRequestMessage Req(HttpMethod method, string url, object? body = null) =>
        new(method, url) { Content = body is null ? null : JsonContent.Create(body) };

    private static IsolationCase Scoped(string method, string template, object? body = null) =>
        new(method, template, w => Req(new HttpMethod(method), template.Replace("{householdId}", w.HouseholdId.ToString(), StringComparison.Ordinal)
            .Replace("{profileId}", w.Owner.Id.ToString(), StringComparison.Ordinal), body), Forbidden, NotAMember);

    private static readonly object Settings = new
    {
        name = "Hijacked",
        currency = "NZD",
        periodStartDay = 1,
        timeZone = "UTC",
        permissions = new { contributorsCanEditOthers = true, contributorsCanDeleteOthers = true, contributorsCanManageCategories = true, contributorsCanInvite = true },
    };

    private static readonly object Category = new { name = "Hijacked", colorHex = "#000000", icon = (string?)null };

    private static readonly object Transaction = new { categoryId = (Guid?)null, type = "income", amountCents = 1, note = "Hijacked", transactionDate = "2026-11-11", version = 1 };

    private static readonly object Recurring = new { categoryId = "0195c0de-0000-7000-8000-000000000001", name = "Hijacked", amountCents = 1, kind = "income", frequency = "weekly", monthlyRule = (object?)null, firstDueDate = "2026-01-01" };

    /// <summary>Every household-scoped or row-addressed route. <see cref="MatrixCoverageTests"/> enforces completeness.</summary>
    public static readonly IReadOnlyList<IsolationCase> Cases =
    [
        // ---- households ----
        Scoped("PUT", "/v1/households/{householdId}/settings", Settings),
        Scoped("GET", "/v1/households/{householdId}/people"),
        Scoped("DELETE", "/v1/households/{householdId}/members/{profileId}"),
        Scoped("POST", "/v1/households/{householdId}/admin-transfer", new { profileId = Guid.NewGuid() }),
        Scoped("POST", "/v1/households/{householdId}/leave", new { deleteIfLast = true }),
        Scoped("GET", "/v1/households/{householdId}/invites"),
        Scoped("POST", "/v1/households/{householdId}/invites"),
        new("DELETE", "/v1/invites/{inviteId}", w => Req(HttpMethod.Delete, $"/v1/invites/{w.InviteId}"), NotFound, "invite.not-found"),

        // ---- categories ----
        Scoped("GET", "/v1/households/{householdId}/categories"),
        Scoped("GET", "/v1/households/{householdId}/categories/page"),
        Scoped("POST", "/v1/households/{householdId}/categories", Category),
        new("PUT", "/v1/categories/{categoryId}", w => Req(HttpMethod.Put, $"/v1/categories/{w.CategoryId}", Category), NotFound, "category.not-found"),
        new("DELETE", "/v1/categories/{categoryId}", w => Req(HttpMethod.Delete, $"/v1/categories/{w.CategoryId}"), NotFound, "category.not-found"),

        // ---- goals (user-scoped: another user's goal is not found) ----
        new("PATCH", "/v1/goals/{goalId}", w => Req(HttpMethod.Patch, $"/v1/goals/{w.GoalId}", new { limitCents = 1, rewardName = "Hijacked", rewardCents = 0 }), NotFound, "goal.not-found"),
        new("DELETE", "/v1/goals/{goalId}", w => Req(HttpMethod.Delete, $"/v1/goals/{w.GoalId}"), NotFound, "goal.not-found"),

        // ---- transactions ----
        Scoped("GET", "/v1/households/{householdId}/transactions"),
        new("GET", "/v1/households/{householdId}/transactions/range", w => Req(HttpMethod.Get, $"/v1/households/{w.HouseholdId}/transactions/range?start=2026-11-01&end=2026-12-01"), Forbidden, NotAMember),
        Scoped("POST", "/v1/households/{householdId}/transactions", Transaction),
        new("PUT", "/v1/transactions/{transactionId}", w => Req(HttpMethod.Put, $"/v1/transactions/{w.TransactionId}", Transaction), NotFound, "transaction.not-found"),
        new("DELETE", "/v1/transactions/{transactionId}", w => Req(HttpMethod.Delete, $"/v1/transactions/{w.TransactionId}"), NotFound, "transaction.not-found"),

        // ---- recurring ----
        Scoped("GET", "/v1/households/{householdId}/recurring"),
        Scoped("POST", "/v1/households/{householdId}/recurring", Recurring),
        new("GET", "/v1/households/{householdId}/recurring/recently-posted", w => Req(HttpMethod.Get, $"/v1/households/{w.HouseholdId}/recurring/recently-posted?since=2026-01-01"), Forbidden, NotAMember),
        Scoped("POST", "/v1/households/{householdId}/recurring/reconcile"),
        new("PUT", "/v1/recurring/{recurringId}", w => Req(HttpMethod.Put, $"/v1/recurring/{w.RecurringId}", Recurring), NotFound, "recurring.not-found"),
        new("POST", "/v1/recurring/{recurringId}/deactivate", w => Req(HttpMethod.Post, $"/v1/recurring/{w.RecurringId}/deactivate"), NotFound, "recurring.not-found"),
        new("DELETE", "/v1/recurring/{recurringId}", w => Req(HttpMethod.Delete, $"/v1/recurring/{w.RecurringId}"), NotFound, "recurring.not-found"),
        new("GET", "/v1/recurring/{recurringId}/confirmed-history", w => Req(HttpMethod.Get, $"/v1/recurring/{w.RecurringId}/confirmed-history"), NotFound, "recurring.not-found"),
        new("POST", "/v1/recurring/{recurringId}/occurrences/skip", w => Req(HttpMethod.Post, $"/v1/recurring/{w.RecurringId}/occurrences/skip", new { occurrenceDate = "2026-11-24" }), NotFound, "recurring.not-found"),
        new("POST", "/v1/recurring/occurrences/{occurrenceId}/undo", w => Req(HttpMethod.Post, $"/v1/recurring/occurrences/{w.OccurrenceId}/undo"), NotFound, "occurrence.not-found"),

        // ---- reports and realtime ----
        new("GET", "/v1/households/{householdId}/reports/period", w => Req(HttpMethod.Get, $"/v1/households/{w.HouseholdId}/reports/period?currentStart=2026-11-01&currentEnd=2026-12-01&previousStart=2026-10-01&previousEnd=2026-11-01"), Forbidden, NotAMember),
        Scoped("GET", "/v1/households/{householdId}/events"),

        // RLS-like: someone else's template ids are silently left out, so the answer is an empty list.
        new("GET", "/v1/recurring/occurrences", w => Req(HttpMethod.Get, $"/v1/recurring/occurrences?ids={w.RecurringId}&start=2026-01-01&end=2027-01-01"), HttpStatusCode.OK, null),
    ];

    public static TheoryData<string> Keys => new(Cases.Select(c => c.Key));
}

public class IsolationTests(IsolationWorld world) : IClassFixture<IsolationWorld>
{
    [Theory]
    [MemberData(nameof(IsolationMatrix.Keys), MemberType = typeof(IsolationMatrix))]
    public async Task A_non_member_can_never_read_or_write_another_household(string key)
    {
        var @case = IsolationMatrix.Cases.Single(c => c.Key == key);

        var response = await world.Outsider.Client.SendAsync(@case.Build(world), Ct);

        Assert.Equal(@case.Status, response.StatusCode);
        if (@case.Code is not null)
        {
            Assert.Equal(@case.Code, await response.CodeAsync());
        }
        else
        {
            Assert.Equal(0, (await response.JsonAsync()).GetArrayLength());
        }
    }

    [Fact]
    public async Task The_household_is_untouched_afterwards()
    {
        foreach (var @case in IsolationMatrix.Cases)
        {
            await world.Outsider.Client.SendAsync(@case.Build(world), Ct);
        }

        var mine = await world.Owner.Client.GetFromJsonAsync<System.Text.Json.JsonElement>("/v1/households", Ct);
        var a = mine.EnumerateArray().Single(h => h.GetProperty("id").GetGuid() == world.HouseholdId);
        Assert.Equal("A", a.GetProperty("name").GetString());
        Assert.Equal("admin", a.GetProperty("role").GetString());

        var categories = await world.Owner.Client.GetFromJsonAsync<System.Text.Json.JsonElement>($"/v1/households/{world.HouseholdId}/categories", Ct);
        Assert.Contains(categories.EnumerateArray(), c => c.GetProperty("id").GetGuid() == world.CategoryId && c.GetProperty("name").GetString() == "Pets");
        Assert.DoesNotContain(categories.EnumerateArray(), c => c.GetProperty("name").GetString() == "Hijacked");

        var ledger = await world.Owner.Client.GetFromJsonAsync<System.Text.Json.JsonElement>($"/v1/households/{world.HouseholdId}/transactions/range?start=2026-01-01&end=2027-01-01", Ct);
        Assert.Equal(2, ledger.GetArrayLength());
        var handEntered = ledger.EnumerateArray().Single(t => t.GetProperty("id").GetGuid() == world.TransactionId);
        Assert.Equal(1, handEntered.GetProperty("version").GetInt32());
        Assert.DoesNotContain(ledger.EnumerateArray(), t => t.GetProperty("note").GetString() == "Hijacked");

        var templates = await world.Owner.Client.GetFromJsonAsync<System.Text.Json.JsonElement>($"/v1/households/{world.HouseholdId}/recurring", Ct);
        var rent = Assert.Single(templates.EnumerateArray());
        Assert.True(rent.GetProperty("active").GetBoolean());
        Assert.Equal("Rent", rent.GetProperty("name").GetString());
        var occurrence = Assert.Single((await world.Owner.Client.GetFromJsonAsync<System.Text.Json.JsonElement>($"/v1/recurring/occurrences?ids={world.RecurringId}&start=2026-01-01&end=2027-01-01", Ct)).EnumerateArray());
        Assert.Equal("confirmed", occurrence.GetProperty("status").GetString());

        var people = await world.Owner.Client.GetFromJsonAsync<System.Text.Json.JsonElement>($"/v1/households/{world.HouseholdId}/people", Ct);
        Assert.Equal(1, people.GetArrayLength());

        var goal = Assert.Single((await world.Owner.Client.GetFromJsonAsync<System.Text.Json.JsonElement>("/v1/goals", Ct)).GetProperty("items").EnumerateArray());
        Assert.Equal(world.GoalId, goal.GetProperty("id").GetGuid());
        Assert.Equal("Beer", goal.GetProperty("rewardName").GetString());
        Assert.Equal(60_000, goal.GetProperty("limitCents").GetInt32());
    }
}
