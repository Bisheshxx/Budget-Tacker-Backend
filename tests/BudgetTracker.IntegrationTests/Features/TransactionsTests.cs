using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BudgetTracker.Infrastructure.Persistence;
using BudgetTracker.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static BudgetTracker.IntegrationTests.Infrastructure.TestUsers;

namespace BudgetTracker.IntegrationTests.Features;

public class TransactionsTests(TestHost host)
{
    private const string Food = "0195c0de-0000-7000-8000-000000000002";
    private readonly ApiFactory _api = host.Factory;

    private static object Body(string date = "2026-11-10", int amount = 1250, string? note = "Lunch", string? categoryId = Food, string type = "expense") =>
        new { categoryId, type, amountCents = amount, note, transactionDate = date };

    private static async Task<JsonElement> Create(TestUser user, Guid householdId, object? body = null)
    {
        var response = await user.Client.PostAsJsonAsync($"/v1/households/{householdId}/transactions", body ?? Body(), Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.JsonAsync();
    }

    private static object Update(JsonElement row, int amount = 999, string? note = "Edited", int? version = null) => new
    {
        categoryId = Food,
        type = "expense",
        amountCents = amount,
        note,
        transactionDate = row.GetProperty("transactionDate").GetString(),
        version = version ?? row.GetProperty("version").GetInt32(),
    };

    private static async Task<(TestUser Admin, TestUser Member, Guid Group)> GroupAsync(ApiFactory api, bool editOthers, bool deleteOthers)
    {
        var admin = await CreateAsync(api);
        var member = await CreateAsync(api);
        var group = await admin.CreateGroupAsync();
        await admin.JoinAsync(group, member);
        await admin.Client.PutAsJsonAsync($"/v1/households/{group}/settings", new
        {
            name = "Flat",
            currency = "NZD",
            periodStartDay = 1,
            timeZone = "UTC",
            permissions = new { contributorsCanEditOthers = editOthers, contributorsCanDeleteOthers = deleteOthers, contributorsCanManageCategories = true, contributorsCanInvite = false },
        }, Ct);
        return (admin, member, group);
    }

    [Fact]
    public async Task Create_stamps_the_author_and_ignores_client_identity_and_links()
    {
        var user = await CreateAsync(_api);
        var other = await CreateAsync(_api);

        var response = await user.Client.PostAsJsonAsync($"/v1/households/{user.PersonalHouseholdId}/transactions", new
        {
            categoryId = Food,
            type = "expense",
            amountCents = 1250,
            note = "  Lunch  ",
            transactionDate = "2026-11-10",
            userId = other.Id,
            createdBy = other.Id,
            recurringTransactionId = Guid.NewGuid(),
        }, Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.JsonAsync();
        Assert.Equal($"/v1/transactions/{body.GetProperty("id").GetGuid()}", response.Headers.Location?.OriginalString);
        Assert.Equal(user.Id, body.GetProperty("createdBy").GetGuid());
        Assert.Equal(user.PersonalHouseholdId, body.GetProperty("householdId").GetGuid());
        Assert.Equal("Lunch", body.GetProperty("note").GetString());
        Assert.Equal("expense", body.GetProperty("type").GetString());
        Assert.Equal("2026-11-10", body.GetProperty("transactionDate").GetString());
        Assert.Equal(1, body.GetProperty("version").GetInt32());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("recurringTransactionId").ValueKind);
        Assert.Equal(JsonValueKind.Null, body.GetProperty("recurringOwnerId").ValueKind);
    }

    [Fact]
    public async Task Another_households_category_is_unavailable_but_null_and_system_are_fine()
    {
        var user = await CreateAsync(_api);
        var other = await CreateAsync(_api);
        var theirs = await other.Client.PostAsJsonAsync($"/v1/households/{other.PersonalHouseholdId}/categories", new { name = "Theirs", colorHex = "#000000", icon = (string?)null }, Ct);
        var theirId = (await theirs.JsonAsync()).GetProperty("id").GetString();

        await (await user.Client.PostAsJsonAsync($"/v1/households/{user.PersonalHouseholdId}/transactions", Body(categoryId: theirId), Ct))
            .AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "transaction.category-unavailable");
        await (await user.Client.PostAsJsonAsync($"/v1/households/{user.PersonalHouseholdId}/transactions", Body(categoryId: Guid.NewGuid().ToString()), Ct))
            .AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "transaction.category-unavailable");
        await Create(user, user.PersonalHouseholdId, Body(categoryId: null));
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(-5, 10)]
    [InlineData(100, 501)]
    public async Task Create_validates(int amount, int noteLength)
    {
        var user = await CreateAsync(_api);
        var response = await user.Client.PostAsJsonAsync($"/v1/households/{user.PersonalHouseholdId}/transactions", Body(amount: amount, note: new string('x', noteLength)), Ct);
        await response.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "validation.failed");
    }

    [Fact]
    public async Task An_unknown_type_is_rejected()
    {
        var user = await CreateAsync(_api);
        var response = await user.Client.PostAsJsonAsync($"/v1/households/{user.PersonalHouseholdId}/transactions", Body(type: "transfer"), Ct);
        Assert.True(response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Update_bumps_the_version_and_stale_versions_conflict()
    {
        var user = await CreateAsync(_api);
        var row = await Create(user, user.PersonalHouseholdId);
        var id = row.GetProperty("id").GetGuid();

        var updated = await user.Client.PutAsJsonAsync($"/v1/transactions/{id}", Update(row), Ct);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var body = await updated.JsonAsync();
        Assert.Equal(2, body.GetProperty("version").GetInt32());
        Assert.Equal(999, body.GetProperty("amountCents").GetInt32());
        Assert.Equal(user.Id, body.GetProperty("updatedBy").GetGuid());
        Assert.Equal(_api.Clock.GetUtcNow(), body.GetProperty("updatedAt").GetDateTimeOffset());

        // Version 1 again: someone else already moved it to 2.
        await (await user.Client.PutAsJsonAsync($"/v1/transactions/{id}", Update(row, amount: 5), Ct))
            .AssertProblemAsync(HttpStatusCode.Conflict, "transaction.stale-version");
    }

    [Fact]
    public async Task Concurrent_edits_of_the_same_version_let_exactly_one_win()
    {
        var user = await CreateAsync(_api);
        var row = await Create(user, user.PersonalHouseholdId);
        var id = row.GetProperty("id").GetGuid();

        var attempts = await Task.WhenAll(Enumerable.Range(1, 6).Select(i =>
            user.Client.PutAsJsonAsync($"/v1/transactions/{id}", Update(row, amount: 100 + i), Ct)));

        Assert.Equal(1, attempts.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.All(attempts.Where(r => r.StatusCode != HttpStatusCode.OK), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
    }

    [Fact]
    public async Task Contributors_edit_and_delete_others_entries_only_with_the_toggles()
    {
        var (admin, member, group) = await GroupAsync(_api, editOthers: false, deleteOthers: false);
        var adminRow = await Create(admin, group);
        var adminRowId = adminRow.GetProperty("id").GetGuid();
        var ownRow = await Create(member, group);

        await (await member.Client.PutAsJsonAsync($"/v1/transactions/{adminRowId}", Update(adminRow), Ct))
            .AssertProblemAsync(HttpStatusCode.Forbidden, "transaction.edit-not-allowed");
        await (await member.Client.DeleteAsync($"/v1/transactions/{adminRowId}", Ct))
            .AssertProblemAsync(HttpStatusCode.Forbidden, "transaction.delete-not-allowed");

        // Their own entries are always theirs; the Admin may change anyone's.
        Assert.Equal(HttpStatusCode.OK, (await member.Client.PutAsJsonAsync($"/v1/transactions/{ownRow.GetProperty("id").GetGuid()}", Update(ownRow), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.Client.DeleteAsync($"/v1/transactions/{ownRow.GetProperty("id").GetGuid()}", Ct)).StatusCode);

        var (admin2, member2, group2) = await GroupAsync(_api, editOthers: true, deleteOthers: true);
        var row2 = await Create(admin2, group2);
        Assert.Equal(HttpStatusCode.OK, (await member2.Client.PutAsJsonAsync($"/v1/transactions/{row2.GetProperty("id").GetGuid()}", Update(row2), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await member2.Client.DeleteAsync($"/v1/transactions/{row2.GetProperty("id").GetGuid()}", Ct)).StatusCode);
    }

    [Fact]
    public async Task A_removed_member_keeps_their_entries_in_the_household()
    {
        var (admin, member, group) = await GroupAsync(_api, editOthers: false, deleteOthers: false);
        var row = await Create(member, group);

        await admin.Client.DeleteAsync($"/v1/households/{group}/members/{member.Id}", Ct);

        var range = await admin.Client.GetFromJsonAsync<JsonElement>($"/v1/households/{group}/transactions/range?start=2026-11-01&end=2026-12-01", Ct);
        var kept = Assert.Single(range.EnumerateArray());
        Assert.Equal(row.GetProperty("id").GetGuid(), kept.GetProperty("id").GetGuid());
        Assert.Equal(member.Id, kept.GetProperty("createdBy").GetGuid());
        await (await member.Client.DeleteAsync($"/v1/transactions/{row.GetProperty("id").GetGuid()}", Ct))
            .AssertProblemAsync(HttpStatusCode.NotFound, "transaction.not-found");
    }

    [Fact]
    public async Task Delete_then_404()
    {
        var user = await CreateAsync(_api);
        var id = (await Create(user, user.PersonalHouseholdId)).GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.NoContent, (await user.Client.DeleteAsync($"/v1/transactions/{id}", Ct)).StatusCode);
        await (await user.Client.DeleteAsync($"/v1/transactions/{id}", Ct)).AssertProblemAsync(HttpStatusCode.NotFound, "transaction.not-found");
        await (await user.Client.PutAsJsonAsync($"/v1/transactions/{id}", Update(JsonDocument.Parse("""{"transactionDate":"2026-11-10","version":1}""").RootElement), Ct))
            .AssertProblemAsync(HttpStatusCode.NotFound, "transaction.not-found");
    }

    [Fact]
    public async Task Page_walks_newest_first_within_the_window()
    {
        var user = await CreateAsync(_api);
        var h = user.PersonalHouseholdId;
        foreach (var date in new[] { "2026-10-31", "2026-11-01", "2026-11-01", "2026-11-05", "2026-11-05", "2026-11-05", "2026-11-30", "2026-12-01" })
        {
            await Create(user, h, Body(date));
        }

        var seen = new List<JsonElement>();
        string? cursor = null;
        do
        {
            var page = await user.Client.GetFromJsonAsync<JsonElement>(
                $"/v1/households/{h}/transactions?from=2026-11-01&to=2026-12-01&limit=2" + (cursor is null ? "" : $"&cursor={cursor}"), Ct);
            seen.AddRange(page.GetProperty("items").EnumerateArray());
            cursor = page.GetProperty("nextCursor").ValueKind == JsonValueKind.Null ? null : page.GetProperty("nextCursor").GetString();
        }
        while (cursor is not null);

        var dates = seen.Select(t => t.GetProperty("transactionDate").GetString()).ToList();
        Assert.Equal(["2026-11-30", "2026-11-05", "2026-11-05", "2026-11-05", "2026-11-01", "2026-11-01"], dates);
        Assert.Equal(6, seen.Select(t => t.GetProperty("id").GetGuid()).Distinct().Count());

        var all = await user.Client.GetFromJsonAsync<JsonElement>($"/v1/households/{h}/transactions", Ct);
        Assert.Equal(8, all.GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task Page_rejects_bad_windows_and_cursors()
    {
        var user = await CreateAsync(_api);
        var h = user.PersonalHouseholdId;
        await (await user.Client.GetAsync($"/v1/households/{h}/transactions?from=2026-11-01&to=2026-11-01", Ct))
            .AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "validation.failed");
        await (await user.Client.GetAsync($"/v1/households/{h}/transactions?cursor=%21%21", Ct))
            .AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "request.invalid-cursor");
    }

    [Fact]
    public async Task Range_is_half_open_and_ascending()
    {
        var user = await CreateAsync(_api);
        var h = user.PersonalHouseholdId;
        foreach (var date in new[] { "2026-11-30", "2026-11-01", "2026-12-01", "2026-10-31" })
        {
            await Create(user, h, Body(date));
        }

        var range = await user.Client.GetFromJsonAsync<JsonElement>($"/v1/households/{h}/transactions/range?start=2026-11-01&end=2026-12-01", Ct);

        Assert.Equal(["2026-11-01", "2026-11-30"], range.EnumerateArray().Select(t => t.GetProperty("transactionDate").GetString()).ToList());
    }

    [Fact]
    public async Task Range_requires_both_ends_in_order()
    {
        var user = await CreateAsync(_api);
        var h = user.PersonalHouseholdId;
        await (await user.Client.GetAsync($"/v1/households/{h}/transactions/range?start=2026-11-01", Ct))
            .AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "validation.failed");
        await (await user.Client.GetAsync($"/v1/households/{h}/transactions/range?start=2026-11-02&end=2026-11-01", Ct))
            .AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "validation.failed");
    }

    [Fact]
    public async Task Range_over_the_row_cap_is_422()
    {
        var user = await CreateAsync(_api);
        await using (var scope = _api.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO transactions (id, household_id, category_id, type, amount_cents, note, transaction_date, created_at, created_by, version)
                SELECT gen_random_uuid(), {user.PersonalHouseholdId}, NULL, 'expense', 100, NULL, DATE '2026-11-01' + (g % 20), now(), {user.Id}, 1
                FROM generate_series(1, 5001) AS g
                """,
                Ct);
        }

        await (await user.Client.GetAsync($"/v1/households/{user.PersonalHouseholdId}/transactions/range?start=2026-11-01&end=2026-12-01", Ct))
            .AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "request.range-too-large");
    }
}
