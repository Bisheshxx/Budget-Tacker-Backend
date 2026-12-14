using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BudgetTracker.Infrastructure.Recurring;
using BudgetTracker.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static BudgetTracker.IntegrationTests.Infrastructure.TestUsers;

namespace BudgetTracker.IntegrationTests.Features;

/// <summary>
/// The clock starts at 2026-11-17T00:00Z: 13:00 on the 17th in Auckland (the test users' zone), still the 16th in
/// Los Angeles. Tests that move the clock use their own host so they never disturb the shared one.
/// </summary>
public class RecurringTests(TestHost host)
{
    private const string Housing = "0195c0de-0000-7000-8000-000000000001";
    private readonly ApiFactory _api = host.Factory;

    private static object Template(
        string firstDueDate = "2026-11-03",
        string frequency = "weekly",
        object? monthlyRule = null,
        int amount = 50_00,
        string name = "Gym",
        string categoryId = Housing,
        string kind = "expense") =>
        new { categoryId, name, amountCents = amount, kind, frequency, monthlyRule, firstDueDate };

    private static async Task<JsonElement> CreateTemplate(TestUser user, Guid householdId, object? body = null)
    {
        var response = await user.Client.PostAsJsonAsync($"/v1/households/{householdId}/recurring", body ?? Template(), Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.JsonAsync();
    }

    private static async Task<List<JsonElement>> Ledger(TestUser user, Guid householdId)
    {
        var rows = await user.Client.GetFromJsonAsync<JsonElement>($"/v1/households/{householdId}/transactions/range?start=2020-01-01&end=2030-01-01", Ct);
        return rows.EnumerateArray().ToList();
    }

    private static async Task<List<JsonElement>> Occurrences(TestUser user, Guid templateId)
    {
        var rows = await user.Client.GetFromJsonAsync<JsonElement>($"/v1/recurring/occurrences?ids={templateId}&start=2020-01-01&end=2030-01-01", Ct);
        return rows.EnumerateArray().ToList();
    }

    private static async Task<JsonElement> Reconcile(TestUser user, Guid householdId)
    {
        var response = await user.Client.PostAsync($"/v1/households/{householdId}/recurring/reconcile", null, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.JsonAsync();
    }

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
            timeZone = "Pacific/Auckland",
            permissions = new { contributorsCanEditOthers = editOthers, contributorsCanDeleteOthers = deleteOthers, contributorsCanManageCategories = true, contributorsCanInvite = false },
        }, Ct);
        return (admin, member, group);
    }

    // ---- create and inline reconcile ---------------------------------------------------

    [Fact]
    public async Task Create_posts_every_missed_occurrence_through_today_as_the_system()
    {
        var user = await CreateAsync(_api);
        var h = user.PersonalHouseholdId;

        var template = await CreateTemplate(user, h);

        Assert.Equal(user.Id, template.GetProperty("createdBy").GetGuid());
        Assert.True(template.GetProperty("active").GetBoolean());
        Assert.Equal(JsonValueKind.Null, template.GetProperty("monthlyRule").ValueKind);

        var ledger = await Ledger(user, h);
        Assert.Equal(["2026-11-03", "2026-11-10", "2026-11-17"], ledger.Select(t => t.GetProperty("transactionDate").GetString()).ToList());
        Assert.All(ledger, t =>
        {
            Assert.Equal(JsonValueKind.Null, t.GetProperty("createdBy").ValueKind);
            Assert.Equal("Gym", t.GetProperty("note").GetString());
            Assert.Equal(50_00, t.GetProperty("amountCents").GetInt32());
            Assert.Equal(Housing, t.GetProperty("categoryId").GetString());
            Assert.Equal(template.GetProperty("id").GetGuid(), t.GetProperty("recurringTransactionId").GetGuid());
            Assert.Equal(user.Id, t.GetProperty("recurringOwnerId").GetGuid());
        });

        var occurrences = await Occurrences(user, template.GetProperty("id").GetGuid());
        Assert.Equal(3, occurrences.Count);
        Assert.All(occurrences, o => Assert.Equal("confirmed", o.GetProperty("status").GetString()));

        // Idempotent: nothing more to post.
        var again = await Reconcile(user, h);
        Assert.Equal(0, again.GetProperty("posted").GetInt32());
        Assert.Equal(3, (await Ledger(user, h)).Count);
    }

    [Fact]
    public async Task Income_templates_post_income()
    {
        var user = await CreateAsync(_api);
        await CreateTemplate(user, user.PersonalHouseholdId, Template(kind: "income", name: "Pay", firstDueDate: "2026-11-17"));

        var posted = Assert.Single(await Ledger(user, user.PersonalHouseholdId));
        Assert.Equal("income", posted.GetProperty("type").GetString());
    }

    [Fact]
    public async Task Today_comes_from_the_households_time_zone()
    {
        var user = await CreateAsync(_api);
        var auckland = await user.CreateGroupAsync("Auckland");
        var la = (await (await user.Client.PostAsJsonAsync("/v1/households", new { name = "LA", currency = "USD", periodStartDay = 1, timeZone = "America/Los_Angeles" }, Ct)).JsonAsync())
            .GetProperty("id").GetGuid();

        await CreateTemplate(user, auckland, Template(firstDueDate: "2026-11-17"));
        await CreateTemplate(user, la, Template(firstDueDate: "2026-11-17"));

        Assert.Single(await Ledger(user, auckland));
        Assert.Empty(await Ledger(user, la));
    }

    [Fact]
    public async Task Monthly_rules_round_trip_and_nth_weekday_derives_the_first_due_date()
    {
        var user = await CreateAsync(_api);
        var h = user.PersonalHouseholdId;

        var rent = await CreateTemplate(user, h, Template(frequency: "monthly", monthlyRule: new { type = "day-of-month", day = 1 }, firstDueDate: "2026-12-01", name: "Rent"));
        Assert.Equal("day-of-month", rent.GetProperty("monthlyRule").GetProperty("type").GetString());
        Assert.Equal(1, rent.GetProperty("monthlyRule").GetProperty("day").GetInt32());

        // Last Friday of November 2026 is the 27th, after today (the 17th): that is the first due date, whatever the client sent.
        var club = await CreateTemplate(user, h, Template(frequency: "monthly", monthlyRule: new { weekday = 5, nth = -1, type = "nth-weekday" }, firstDueDate: "1999-01-01", name: "Club"));
        Assert.Equal("2026-11-27", club.GetProperty("firstDueDate").GetString());
        Assert.Equal(5, club.GetProperty("monthlyRule").GetProperty("weekday").GetInt32());
        Assert.Equal(-1, club.GetProperty("monthlyRule").GetProperty("nth").GetInt32());
        Assert.Empty(await Ledger(user, h));
    }

    [Fact]
    public async Task Create_validates_the_rule_and_the_category()
    {
        var user = await CreateAsync(_api);
        var other = await CreateAsync(_api);
        var h = user.PersonalHouseholdId;
        var theirs = (await (await other.Client.PostAsJsonAsync($"/v1/households/{other.PersonalHouseholdId}/categories", new { name = "Theirs", colorHex = "#000000", icon = (string?)null }, Ct)).JsonAsync())
            .GetProperty("id").GetString()!;

        async Task Expect(object body, HttpStatusCode status, string code) =>
            await (await user.Client.PostAsJsonAsync($"/v1/households/{h}/recurring", body, Ct)).AssertProblemAsync(status, code);

        await Expect(Template(frequency: "monthly"), HttpStatusCode.UnprocessableEntity, "recurring.rule-mismatch");
        await Expect(Template(monthlyRule: new { type = "day-of-month", day = 3 }), HttpStatusCode.UnprocessableEntity, "recurring.rule-mismatch");
        await Expect(Template(frequency: "monthly", monthlyRule: new { type = "day-of-month", day = 31 }), HttpStatusCode.UnprocessableEntity, "validation.failed");
        await Expect(Template(frequency: "monthly", monthlyRule: new { type = "nth-weekday", weekday = 7, nth = 1 }), HttpStatusCode.UnprocessableEntity, "validation.failed");
        await Expect(Template(frequency: "monthly", monthlyRule: new { type = "nth-weekday", weekday = 1, nth = 5 }), HttpStatusCode.UnprocessableEntity, "validation.failed");
        await Expect(Template(amount: 0), HttpStatusCode.UnprocessableEntity, "validation.failed");
        await Expect(Template(name: new string('x', 61)), HttpStatusCode.UnprocessableEntity, "validation.failed");
        await Expect(Template(categoryId: theirs), HttpStatusCode.UnprocessableEntity, "recurring.category-unavailable");
    }

    // ---- update, deactivate, delete ---------------------------------------------------

    [Fact]
    public async Task Update_changes_only_future_occurrences()
    {
        var factory = host.CreateFactory(new Dictionary<string, string>());
        await using var _ = factory;
        var user = await CreateAsync(factory);
        var h = user.PersonalHouseholdId;
        var template = await CreateTemplate(user, h, Template(firstDueDate: "2026-11-17"));
        var id = template.GetProperty("id").GetGuid();

        var updated = await user.Client.PutAsJsonAsync($"/v1/recurring/{id}", Template(firstDueDate: "2026-11-17", amount: 75_00, name: "Gym+"), Ct);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal(75_00, (await updated.JsonAsync()).GetProperty("amountCents").GetInt32());

        await factory.AdvanceAsync(TimeSpan.FromDays(7), user);
        await Reconcile(user, h);

        var ledger = await Ledger(user, h);
        Assert.Equal([50_00, 75_00], ledger.Select(t => t.GetProperty("amountCents").GetInt32()).ToList());
        Assert.Equal(["Gym", "Gym+"], ledger.Select(t => t.GetProperty("note").GetString()).ToList());
    }

    [Fact]
    public async Task Template_permissions_follow_creator_admin_and_toggles()
    {
        var (admin, member, group) = await GroupAsync(_api, editOthers: false, deleteOthers: false);
        var adminsId = (await CreateTemplate(admin, group, Template(firstDueDate: "2026-12-30"))).GetProperty("id").GetGuid();
        var ownId = (await CreateTemplate(member, group, Template(firstDueDate: "2026-12-30", name: "Mine"))).GetProperty("id").GetGuid();

        await (await member.Client.PutAsJsonAsync($"/v1/recurring/{adminsId}", Template(firstDueDate: "2026-12-30"), Ct))
            .AssertProblemAsync(HttpStatusCode.Forbidden, "recurring.edit-not-allowed");
        await (await member.Client.PostAsync($"/v1/recurring/{adminsId}/deactivate", null, Ct))
            .AssertProblemAsync(HttpStatusCode.Forbidden, "recurring.edit-not-allowed");
        await (await member.Client.PostAsJsonAsync($"/v1/recurring/{adminsId}/occurrences/skip", new { occurrenceDate = "2026-12-30" }, Ct))
            .AssertProblemAsync(HttpStatusCode.Forbidden, "recurring.edit-not-allowed");
        await (await member.Client.DeleteAsync($"/v1/recurring/{adminsId}", Ct))
            .AssertProblemAsync(HttpStatusCode.Forbidden, "recurring.delete-not-allowed");

        Assert.Equal(HttpStatusCode.OK, (await member.Client.PutAsJsonAsync($"/v1/recurring/{ownId}", Template(firstDueDate: "2026-12-30", name: "Mine2"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.Client.PostAsync($"/v1/recurring/{ownId}/deactivate", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await member.Client.DeleteAsync($"/v1/recurring/{ownId}", Ct)).StatusCode);
    }

    [Fact]
    public async Task Deactivate_is_idempotent_and_stops_posting()
    {
        var factory = host.CreateFactory(new Dictionary<string, string>());
        await using var _ = factory;
        var user = await CreateAsync(factory);
        var h = user.PersonalHouseholdId;
        var id = (await CreateTemplate(user, h, Template(firstDueDate: "2026-11-17"))).GetProperty("id").GetGuid();

        var first = await (await user.Client.PostAsync($"/v1/recurring/{id}/deactivate", null, Ct)).JsonAsync();
        await factory.AdvanceAsync(TimeSpan.FromHours(1), user);
        var second = await (await user.Client.PostAsync($"/v1/recurring/{id}/deactivate", null, Ct)).JsonAsync();

        Assert.False(first.GetProperty("active").GetBoolean());
        Assert.Equal(first.GetProperty("deactivatedAt").GetDateTimeOffset(), second.GetProperty("deactivatedAt").GetDateTimeOffset());

        await factory.AdvanceAsync(TimeSpan.FromDays(14), user);
        Assert.Equal(0, (await Reconcile(user, h)).GetProperty("posted").GetInt32());
        Assert.Single(await Ledger(user, h));

        var all = await user.Client.GetFromJsonAsync<JsonElement>($"/v1/households/{h}/recurring", Ct);
        var active = await user.Client.GetFromJsonAsync<JsonElement>($"/v1/households/{h}/recurring?active=true", Ct);
        Assert.Equal(1, all.GetArrayLength());
        Assert.Equal(0, active.GetArrayLength());
    }

    [Fact]
    public async Task Delete_keeps_posted_transactions_unlinked()
    {
        var user = await CreateAsync(_api);
        var h = user.PersonalHouseholdId;
        var id = (await CreateTemplate(user, h)).GetProperty("id").GetGuid();
        Assert.True((await user.Client.GetFromJsonAsync<JsonElement>($"/v1/recurring/{id}/confirmed-history", Ct)).GetProperty("hasConfirmedHistory").GetBoolean());

        Assert.Equal(HttpStatusCode.NoContent, (await user.Client.DeleteAsync($"/v1/recurring/{id}", Ct)).StatusCode);

        var ledger = await Ledger(user, h);
        Assert.Equal(3, ledger.Count);
        Assert.All(ledger, t =>
        {
            Assert.Equal(JsonValueKind.Null, t.GetProperty("recurringTransactionId").ValueKind);
            Assert.Equal(JsonValueKind.Null, t.GetProperty("recurringOwnerId").ValueKind);
            Assert.Equal("Gym", t.GetProperty("note").GetString());
        });
        await (await user.Client.GetAsync($"/v1/recurring/{id}/confirmed-history", Ct)).AssertProblemAsync(HttpStatusCode.NotFound, "recurring.not-found");
        await (await user.Client.DeleteAsync($"/v1/recurring/{id}", Ct)).AssertProblemAsync(HttpStatusCode.NotFound, "recurring.not-found");
    }

    [Fact]
    public async Task Confirmed_history_is_false_before_anything_posts()
    {
        var user = await CreateAsync(_api);
        var id = (await CreateTemplate(user, user.PersonalHouseholdId, Template(firstDueDate: "2026-12-30"))).GetProperty("id").GetGuid();
        Assert.False((await user.Client.GetFromJsonAsync<JsonElement>($"/v1/recurring/{id}/confirmed-history", Ct)).GetProperty("hasConfirmedHistory").GetBoolean());
    }

    // ---- undo and skip -------------------------------------------------------------

    [Fact]
    public async Task Undo_deletes_the_entry_and_it_never_reposts()
    {
        var user = await CreateAsync(_api);
        var h = user.PersonalHouseholdId;
        var templateId = (await CreateTemplate(user, h)).GetProperty("id").GetGuid();
        var posted = (await Occurrences(user, templateId)).First();
        var occurrenceId = posted.GetProperty("id").GetGuid();

        var undone = await user.Client.PostAsync($"/v1/recurring/occurrences/{occurrenceId}/undo", null, Ct);
        Assert.Equal(HttpStatusCode.OK, undone.StatusCode);
        var body = await undone.JsonAsync();
        Assert.Equal("skipped", body.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("transactionId").ValueKind);
        Assert.Equal(2, (await Ledger(user, h)).Count);

        Assert.Equal(0, (await Reconcile(user, h)).GetProperty("posted").GetInt32());
        Assert.Equal(2, (await Ledger(user, h)).Count);

        // Idempotent.
        Assert.Equal(HttpStatusCode.OK, (await user.Client.PostAsync($"/v1/recurring/occurrences/{occurrenceId}/undo", null, Ct)).StatusCode);
        await (await user.Client.PostAsync($"/v1/recurring/occurrences/{Guid.NewGuid()}/undo", null, Ct))
            .AssertProblemAsync(HttpStatusCode.NotFound, "occurrence.not-found");
    }

    [Fact]
    public async Task Deleting_a_posted_entry_has_undo_semantics()
    {
        var user = await CreateAsync(_api);
        var h = user.PersonalHouseholdId;
        var templateId = (await CreateTemplate(user, h)).GetProperty("id").GetGuid();
        var entry = (await Ledger(user, h)).First();

        Assert.Equal(HttpStatusCode.NoContent, (await user.Client.DeleteAsync($"/v1/transactions/{entry.GetProperty("id").GetGuid()}", Ct)).StatusCode);

        var occurrence = (await Occurrences(user, templateId)).Single(o => o.GetProperty("occurrenceDate").GetString() == entry.GetProperty("transactionDate").GetString());
        Assert.Equal("skipped", occurrence.GetProperty("status").GetString());
        Assert.Equal(0, (await Reconcile(user, h)).GetProperty("posted").GetInt32());
        Assert.Equal(2, (await Ledger(user, h)).Count);
    }

    [Fact]
    public async Task A_contributor_cannot_undo_an_auto_posted_entry_without_the_delete_toggle()
    {
        var (admin, member, group) = await GroupAsync(_api, editOthers: false, deleteOthers: false);
        var templateId = (await CreateTemplate(member, group, Template(firstDueDate: "2026-11-17"))).GetProperty("id").GetGuid();
        var occurrenceId = (await Occurrences(member, templateId)).Single().GetProperty("id").GetGuid();

        // Even the template's creator: an auto-posted entry has no author.
        await (await member.Client.PostAsync($"/v1/recurring/occurrences/{occurrenceId}/undo", null, Ct))
            .AssertProblemAsync(HttpStatusCode.Forbidden, "transaction.delete-not-allowed");
        Assert.Equal(HttpStatusCode.OK, (await admin.Client.PostAsync($"/v1/recurring/occurrences/{occurrenceId}/undo", null, Ct)).StatusCode);
    }

    [Fact]
    public async Task Skip_ahead_resolves_a_future_date_so_it_never_posts()
    {
        var factory = host.CreateFactory(new Dictionary<string, string>());
        await using var _ = factory;
        var user = await CreateAsync(factory);
        var h = user.PersonalHouseholdId;
        var id = (await CreateTemplate(user, h, Template(firstDueDate: "2026-11-17"))).GetProperty("id").GetGuid();

        await (await user.Client.PostAsJsonAsync($"/v1/recurring/{id}/occurrences/skip", new { occurrenceDate = "2026-11-25" }, Ct))
            .AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "occurrence.not-a-due-date");
        await (await user.Client.PostAsJsonAsync($"/v1/recurring/{id}/occurrences/skip", new { occurrenceDate = "2026-11-17" }, Ct))
            .AssertProblemAsync(HttpStatusCode.Conflict, "occurrence.already-confirmed");

        var skipped = await user.Client.PostAsJsonAsync($"/v1/recurring/{id}/occurrences/skip", new { occurrenceDate = "2026-11-24" }, Ct);
        Assert.Equal(HttpStatusCode.OK, skipped.StatusCode);
        Assert.Equal("skipped", (await skipped.JsonAsync()).GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.OK, (await user.Client.PostAsJsonAsync($"/v1/recurring/{id}/occurrences/skip", new { occurrenceDate = "2026-11-24" }, Ct)).StatusCode);

        await factory.AdvanceAsync(TimeSpan.FromDays(14), user);
        await Reconcile(user, h);

        Assert.Equal(["2026-11-17", "2026-12-01"], (await Ledger(user, h)).Select(t => t.GetProperty("transactionDate").GetString()).ToList());
    }

    // ---- reads -------------------------------------------------------------------------

    [Fact]
    public async Task Occurrences_in_range_omit_templates_the_caller_cannot_see()
    {
        var user = await CreateAsync(_api);
        var other = await CreateAsync(_api);
        var mine = (await CreateTemplate(user, user.PersonalHouseholdId)).GetProperty("id").GetGuid();
        var theirs = (await CreateTemplate(other, other.PersonalHouseholdId)).GetProperty("id").GetGuid();

        var rows = await user.Client.GetFromJsonAsync<JsonElement>($"/v1/recurring/occurrences?ids={mine}&ids={theirs}&start=2026-11-04&end=2026-11-17", Ct);

        var only = Assert.Single(rows.EnumerateArray());
        Assert.Equal(mine, only.GetProperty("recurringTransactionId").GetGuid());
        Assert.Equal("2026-11-10", only.GetProperty("occurrenceDate").GetString());
    }

    [Fact]
    public async Task Occurrences_in_range_cap_the_ids_and_need_a_range()
    {
        var user = await CreateAsync(_api);
        var ids = string.Join("&", Enumerable.Range(0, 201).Select(_ => $"ids={Guid.NewGuid()}"));

        await (await user.Client.GetAsync($"/v1/recurring/occurrences?{ids}&start=2026-11-01&end=2026-12-01", Ct))
            .AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "request.too-many-ids");
        await (await user.Client.GetAsync($"/v1/recurring/occurrences?ids={Guid.NewGuid()}&start=2026-11-01", Ct))
            .AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "validation.failed");
    }

    [Fact]
    public async Task Recently_posted_joins_occurrence_template_and_transaction()
    {
        var user = await CreateAsync(_api);
        var h = user.PersonalHouseholdId;
        var templateId = (await CreateTemplate(user, h)).GetProperty("id").GetGuid();

        var items = await user.Client.GetFromJsonAsync<JsonElement>($"/v1/households/{h}/recurring/recently-posted?since=2026-11-10", Ct);

        Assert.Equal(["2026-11-17", "2026-11-10"], items.EnumerateArray().Select(i => i.GetProperty("occurrence").GetProperty("occurrenceDate").GetString()).ToList());
        var first = items[0];
        Assert.Equal(templateId, first.GetProperty("recurringTransaction").GetProperty("id").GetGuid());
        Assert.Equal(first.GetProperty("occurrence").GetProperty("transactionId").GetGuid(), first.GetProperty("transaction").GetProperty("id").GetGuid());

        await (await user.Client.GetAsync($"/v1/households/{h}/recurring/recently-posted", Ct))
            .AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "validation.failed");
    }

    // ---- concurrency and the worker ---------------------------------------------------

    [Fact]
    public async Task Ten_parallel_reconciles_post_each_date_exactly_once()
    {
        var factory = host.CreateFactory(new Dictionary<string, string>());
        await using var _ = factory;
        var user = await CreateAsync(factory);
        var h = user.PersonalHouseholdId;
        var templateId = (await CreateTemplate(user, h, Template(firstDueDate: "2026-11-24"))).GetProperty("id").GetGuid();
        await factory.AdvanceAsync(TimeSpan.FromDays(35), user);

        var results = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => Reconcile(user, h)));

        Assert.Equal(5, results.Sum(r => r.GetProperty("posted").GetInt32()));
        var ledger = await Ledger(user, h);
        Assert.Equal(5, ledger.Count);
        Assert.Equal(5, ledger.Select(t => t.GetProperty("transactionDate").GetString()).Distinct().Count());
        Assert.Equal(5, (await Occurrences(user, templateId)).Count);
    }

    [Fact]
    public async Task The_worker_sweep_posts_for_every_household_and_concurrent_sweeps_never_duplicate()
    {
        var factory = await host.CreateIsolatedFactoryAsync();
        await using var _ = factory;
        var a = await CreateAsync(factory);
        var b = await CreateAsync(factory);
        await CreateTemplate(a, a.PersonalHouseholdId, Template(firstDueDate: "2026-11-24"));
        await CreateTemplate(b, b.PersonalHouseholdId, Template(firstDueDate: "2026-11-25", frequency: "fortnightly"));
        await factory.AdvanceAsync(TimeSpan.FromDays(14), a, b);

        var worker = factory.Services.GetRequiredService<RecurringReconcileWorker>();
        await Task.WhenAll(worker.SweepAsync(Ct), worker.SweepAsync(Ct), worker.SweepAsync(Ct));

        Assert.Equal(["2026-11-24", "2026-12-01"], (await Ledger(a, a.PersonalHouseholdId)).Select(t => t.GetProperty("transactionDate").GetString()).ToList());
        Assert.Equal(["2026-11-25"], (await Ledger(b, b.PersonalHouseholdId)).Select(t => t.GetProperty("transactionDate").GetString()).ToList());
    }
}
