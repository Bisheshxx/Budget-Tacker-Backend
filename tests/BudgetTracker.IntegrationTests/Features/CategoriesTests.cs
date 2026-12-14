using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BudgetTracker.IntegrationTests.Infrastructure;
using Xunit;
using static BudgetTracker.IntegrationTests.Infrastructure.TestUsers;

namespace BudgetTracker.IntegrationTests.Features;

public class CategoriesTests(TestHost host)
{
    private const string Uncategorized = "0195c0de-0000-7000-8000-000000000006";
    private readonly ApiFactory _api = host.Factory;

    private static object Body(string name = "Pets", string colorHex = "#a1b2c3", string? icon = "dog") => new { name, colorHex, icon };

    private static async Task<JsonElement> Create(TestUser user, Guid householdId, string name = "Pets")
    {
        var response = await user.Client.PostAsJsonAsync($"/v1/households/{householdId}/categories", Body(name), Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.JsonAsync();
    }

    private static async Task<(TestUser Admin, TestUser Member, Guid Group)> GroupAsync(ApiFactory api, bool manage = false)
    {
        var admin = await CreateAsync(api);
        var member = await CreateAsync(api);
        var group = await admin.CreateGroupAsync();
        await admin.JoinAsync(group, member);

        // The toggle is on by default (as in Supabase); set it explicitly either way.
        await admin.Client.PutAsJsonAsync($"/v1/households/{group}/settings", new
        {
            name = "Flat",
            currency = "NZD",
            periodStartDay = 1,
            timeZone = "UTC",
            permissions = new { contributorsCanEditOthers = false, contributorsCanDeleteOthers = false, contributorsCanManageCategories = manage, contributorsCanInvite = false },
        }, Ct);

        return (admin, member, group);
    }

    [Fact]
    public async Task List_has_the_system_categories_and_the_households_own_by_name()
    {
        var user = await CreateAsync(_api);
        await Create(user, user.PersonalHouseholdId, "Aardvarks");
        var other = await CreateAsync(_api);
        await Create(other, other.PersonalHouseholdId, "Secret");

        var list = await user.Client.GetFromJsonAsync<JsonElement>($"/v1/households/{user.PersonalHouseholdId}/categories", Ct);
        var names = list.EnumerateArray().Select(c => c.GetProperty("name").GetString()).ToList();

        Assert.Equal(8, names.Count);
        Assert.Equal("Aardvarks", names[0]);
        Assert.Equal(names.Order(StringComparer.Ordinal), names);
        Assert.DoesNotContain("Secret", names);
        var system = list.EnumerateArray().First(c => c.GetProperty("isSystem").GetBoolean());
        Assert.Equal(JsonValueKind.Null, system.GetProperty("householdId").ValueKind);
    }

    [Fact]
    public async Task Create_returns_201_with_location_and_trims_the_name()
    {
        var user = await CreateAsync(_api);

        var response = await user.Client.PostAsJsonAsync($"/v1/households/{user.PersonalHouseholdId}/categories", Body("  Pets "), Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.JsonAsync();
        Assert.Equal("Pets", body.GetProperty("name").GetString());
        Assert.Equal(user.PersonalHouseholdId, body.GetProperty("householdId").GetGuid());
        Assert.False(body.GetProperty("isSystem").GetBoolean());
        Assert.Equal($"/v1/categories/{body.GetProperty("id").GetGuid()}", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Duplicate_names_in_one_household_are_409_but_fine_across_households()
    {
        var user = await CreateAsync(_api);
        await Create(user, user.PersonalHouseholdId);
        var group = await user.CreateGroupAsync();

        await (await user.Client.PostAsJsonAsync($"/v1/households/{user.PersonalHouseholdId}/categories", Body(), Ct))
            .AssertProblemAsync(HttpStatusCode.Conflict, "category.name-taken");
        await Create(user, group);
    }

    [Theory]
    [InlineData("", "#a1b2c3")]
    [InlineData("Pets", "red")]
    [InlineData("Pets", "#a1b2c")]
    public async Task Create_validates(string name, string colorHex)
    {
        var user = await CreateAsync(_api);
        var response = await user.Client.PostAsJsonAsync($"/v1/households/{user.PersonalHouseholdId}/categories", Body(name, colorHex), Ct);
        await response.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "validation.failed");
    }

    [Fact]
    public async Task Contributors_manage_categories_only_with_the_toggle()
    {
        var (admin, member, group) = await GroupAsync(_api);
        var category = await Create(admin, group);
        var id = category.GetProperty("id").GetGuid();

        await (await member.Client.PostAsJsonAsync($"/v1/households/{group}/categories", Body("Mine"), Ct))
            .AssertProblemAsync(HttpStatusCode.Forbidden, "category.manage-not-allowed");
        await (await member.Client.PutAsJsonAsync($"/v1/categories/{id}", Body("Renamed"), Ct))
            .AssertProblemAsync(HttpStatusCode.Forbidden, "category.manage-not-allowed");
        await (await member.Client.DeleteAsync($"/v1/categories/{id}", Ct))
            .AssertProblemAsync(HttpStatusCode.Forbidden, "category.manage-not-allowed");

        var (admin2, member2, group2) = await GroupAsync(_api, manage: true);
        var theirs = (await Create(admin2, group2)).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Created, (await member2.Client.PostAsJsonAsync($"/v1/households/{group2}/categories", Body("Mine"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await member2.Client.PutAsJsonAsync($"/v1/categories/{theirs}", Body("Renamed"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await member2.Client.DeleteAsync($"/v1/categories/{theirs}", Ct)).StatusCode);
    }

    [Fact]
    public async Task Update_changes_the_fields_and_checks_the_name()
    {
        var user = await CreateAsync(_api);
        var pets = (await Create(user, user.PersonalHouseholdId)).GetProperty("id").GetGuid();
        await Create(user, user.PersonalHouseholdId, "Garden");

        var ok = await user.Client.PutAsJsonAsync($"/v1/categories/{pets}", Body("Animals", "#000000", null), Ct);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var body = await ok.JsonAsync();
        Assert.Equal("Animals", body.GetProperty("name").GetString());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("icon").ValueKind);

        // Keeping its own name is not a clash; taking another's is.
        Assert.Equal(HttpStatusCode.OK, (await user.Client.PutAsJsonAsync($"/v1/categories/{pets}", Body("Animals"), Ct)).StatusCode);
        await (await user.Client.PutAsJsonAsync($"/v1/categories/{pets}", Body("Garden"), Ct))
            .AssertProblemAsync(HttpStatusCode.Conflict, "category.name-taken");
    }

    [Fact]
    public async Task System_categories_are_read_only()
    {
        var user = await CreateAsync(_api);

        await (await user.Client.PutAsJsonAsync($"/v1/categories/{Uncategorized}", Body(), Ct))
            .AssertProblemAsync(HttpStatusCode.Forbidden, "category.system-readonly");
        await (await user.Client.DeleteAsync($"/v1/categories/{Uncategorized}", Ct))
            .AssertProblemAsync(HttpStatusCode.Forbidden, "category.system-readonly");
    }

    [Fact]
    public async Task Unknown_category_is_404()
    {
        var user = await CreateAsync(_api);
        await (await user.Client.DeleteAsync($"/v1/categories/{Guid.NewGuid()}", Ct))
            .AssertProblemAsync(HttpStatusCode.NotFound, "category.not-found");
    }

    [Fact]
    public async Task Delete_sends_its_transactions_to_uncategorized()
    {
        var user = await CreateAsync(_api);
        var pets = (await Create(user, user.PersonalHouseholdId)).GetProperty("id").GetGuid();
        var created = await user.Client.PostAsJsonAsync($"/v1/households/{user.PersonalHouseholdId}/transactions", new
        {
            categoryId = pets,
            type = "expense",
            amountCents = 1200,
            note = "Food",
            transactionDate = "2026-11-10",
        }, Ct);
        var transactionId = (await created.JsonAsync()).GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.NoContent, (await user.Client.DeleteAsync($"/v1/categories/{pets}", Ct)).StatusCode);

        var range = await user.Client.GetFromJsonAsync<JsonElement>($"/v1/households/{user.PersonalHouseholdId}/transactions/range?start=2026-11-01&end=2026-12-01", Ct);
        var row = range.EnumerateArray().Single(t => t.GetProperty("id").GetGuid() == transactionId);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("categoryId").ValueKind);
    }

    [Fact]
    public async Task A_category_used_by_a_template_cannot_be_deleted()
    {
        var user = await CreateAsync(_api);
        var pets = (await Create(user, user.PersonalHouseholdId)).GetProperty("id").GetGuid();
        var template = await user.Client.PostAsJsonAsync($"/v1/households/{user.PersonalHouseholdId}/recurring", new
        {
            categoryId = pets,
            name = "Vet plan",
            amountCents = 2500,
            kind = "expense",
            frequency = "weekly",
            monthlyRule = (object?)null,
            firstDueDate = "2026-12-20",
        }, Ct);
        Assert.Equal(HttpStatusCode.Created, template.StatusCode);

        await (await user.Client.DeleteAsync($"/v1/categories/{pets}", Ct))
            .AssertProblemAsync(HttpStatusCode.Conflict, "category.in-use-by-recurring");
    }

    [Fact]
    public async Task Page_walks_newest_first_without_gaps_or_repeats()
    {
        var user = await CreateAsync(_api);
        var ids = new List<Guid>();
        for (var i = 0; i < 5; i++)
        {
            _api.Clock.Advance(TimeSpan.FromSeconds(1));
            ids.Add((await Create(user, user.PersonalHouseholdId, $"C{i}")).GetProperty("id").GetGuid());
        }

        var seen = new List<Guid>();
        string? cursor = null;
        do
        {
            var url = $"/v1/households/{user.PersonalHouseholdId}/categories/page?limit=3" + (cursor is null ? "" : $"&cursor={cursor}");
            var page = await user.Client.GetFromJsonAsync<JsonElement>(url, Ct);
            seen.AddRange(page.GetProperty("items").EnumerateArray().Select(c => c.GetProperty("id").GetGuid()));
            cursor = page.GetProperty("nextCursor").ValueKind == JsonValueKind.Null ? null : page.GetProperty("nextCursor").GetString();
        }
        while (cursor is not null);

        Assert.Equal(12, seen.Count);
        Assert.Equal(seen.Count, seen.Distinct().Count());
        Assert.Equal(Enumerable.Reverse(ids), seen.Take(5));
    }

    [Fact]
    public async Task Page_rejects_a_bad_cursor_and_limit()
    {
        var user = await CreateAsync(_api);
        await (await user.Client.GetAsync($"/v1/households/{user.PersonalHouseholdId}/categories/page?cursor=garbage", Ct))
            .AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "request.invalid-cursor");
        await (await user.Client.GetAsync($"/v1/households/{user.PersonalHouseholdId}/categories/page?limit=500", Ct))
            .AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "validation.failed");
    }
}
