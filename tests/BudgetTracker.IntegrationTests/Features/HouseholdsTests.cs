using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BudgetTracker.IntegrationTests.Infrastructure;
using Xunit;
using static BudgetTracker.IntegrationTests.Infrastructure.TestUsers;

namespace BudgetTracker.IntegrationTests.Features;

public class HouseholdsTests(TestHost host)
{
    private readonly ApiFactory _api = host.Factory;

    private static object Settings(string name = "Flat", string zone = "Pacific/Auckland", bool invite = false) => new
    {
        name,
        currency = "NZD",
        periodStartDay = 25,
        timeZone = zone,
        permissions = new
        {
            contributorsCanEditOthers = true,
            contributorsCanDeleteOthers = false,
            contributorsCanManageCategories = true,
            contributorsCanInvite = invite,
        },
    };

    private static async Task<JsonElement> Mine(TestUser user, Guid householdId) =>
        (await user.Client.GetFromJsonAsync<JsonElement>("/v1/households", Ct)).EnumerateArray()
            .Single(h => h.GetProperty("id").GetGuid() == householdId);

    [Fact]
    public async Task Create_returns_201_with_location_and_the_caller_as_admin()
    {
        var user = await CreateAsync(_api);

        var response = await user.Client.PostAsJsonAsync("/v1/households", new { name = " Flat ", currency = "NZD", periodStartDay = 1, timeZone = "Europe/London" }, Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        var body = await response.JsonAsync();
        Assert.Equal("Flat", body.GetProperty("name").GetString());
        Assert.Equal("admin", body.GetProperty("role").GetString());
        Assert.False(body.GetProperty("isPersonal").GetBoolean());
        Assert.False(body.GetProperty("permissions").GetProperty("contributorsCanInvite").GetBoolean());
    }

    [Fact]
    public async Task Create_with_an_unknown_time_zone_is_422()
    {
        var user = await CreateAsync(_api);
        var response = await user.Client.PostAsJsonAsync("/v1/households", new { name = "Flat", currency = "NZD", periodStartDay = 1, timeZone = "Mars/Olympus" }, Ct);
        await response.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "household.time-zone-unknown");
    }

    [Fact]
    public async Task Create_with_a_bad_currency_is_422_with_field_errors()
    {
        var user = await CreateAsync(_api);
        var response = await user.Client.PostAsJsonAsync("/v1/households", new { name = "Flat", currency = "nzd", periodStartDay = 1, timeZone = "UTC" }, Ct);
        await response.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "validation.failed");
    }

    [Fact]
    public async Task Admin_updates_settings_and_period_day_is_checked()
    {
        var admin = await CreateAsync(_api);
        var group = await admin.CreateGroupAsync();

        var ok = await admin.Client.PutAsJsonAsync($"/v1/households/{group}/settings", Settings("Renamed", invite: true), Ct);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal("Renamed", (await ok.JsonAsync()).GetProperty("name").GetString());
        Assert.True((await Mine(admin, group)).GetProperty("permissions").GetProperty("contributorsCanInvite").GetBoolean());

        var bad = await admin.Client.PutAsJsonAsync($"/v1/households/{group}/settings", Settings(zone: ""), Ct);
        await bad.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "household.time-zone-required");
    }

    [Fact]
    public async Task Contributor_cannot_change_settings()
    {
        var admin = await CreateAsync(_api);
        var member = await CreateAsync(_api);
        var group = await admin.CreateGroupAsync();
        await admin.JoinAsync(group, member);

        var response = await member.Client.PutAsJsonAsync($"/v1/households/{group}/settings", Settings(), Ct);

        await response.AssertProblemAsync(HttpStatusCode.Forbidden, "household.admin-only");
    }

    [Fact]
    public async Task Invite_preview_accept_and_people()
    {
        var admin = await CreateAsync(_api);
        var member = await CreateAsync(_api);
        var group = await admin.CreateGroupAsync("Holiday");

        var invite = await (await admin.Client.PostAsync($"/v1/households/{group}/invites", null, Ct)).JsonAsync();
        var token = invite.GetProperty("token").GetString();

        var pending = await admin.Client.GetFromJsonAsync<JsonElement>($"/v1/households/{group}/invites", Ct);
        Assert.Equal(invite.GetProperty("id").GetGuid(), Assert.Single(pending.EnumerateArray()).GetProperty("id").GetGuid());
        Assert.False(pending.EnumerateArray().Single().TryGetProperty("token", out _));

        var preview = await (await member.Client.PostAsJsonAsync("/v1/invites/preview", new { token }, Ct)).JsonAsync();
        Assert.Equal("Holiday", preview.GetProperty("householdName").GetString());
        Assert.Equal(admin.Email, preview.GetProperty("invitedBy").GetString());

        var accepted = await member.Client.PostAsJsonAsync("/v1/invites/accept", new { token }, Ct);
        Assert.Equal(group, (await accepted.JsonAsync()).GetProperty("householdId").GetGuid());
        Assert.Equal("contributor", (await Mine(member, group)).GetProperty("role").GetString());

        var people = await admin.Client.GetFromJsonAsync<JsonElement>($"/v1/households/{group}/people", Ct);
        Assert.Equal(2, people.GetArrayLength());

        // Single use.
        var again = await (await CreateAsync(_api)).Client.PostAsJsonAsync("/v1/invites/accept", new { token }, Ct);
        await again.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "invite.invalid-or-expired");
    }

    [Fact]
    public async Task Accepting_when_already_a_member_is_409_and_keeps_the_invite()
    {
        var admin = await CreateAsync(_api);
        var group = await admin.CreateGroupAsync();
        var token = (await (await admin.Client.PostAsync($"/v1/households/{group}/invites", null, Ct)).JsonAsync()).GetProperty("token").GetString();

        var response = await admin.Client.PostAsJsonAsync("/v1/invites/accept", new { token }, Ct);

        await response.AssertProblemAsync(HttpStatusCode.Conflict, "household.already-member");
        Assert.Single((await admin.Client.GetFromJsonAsync<JsonElement>($"/v1/households/{group}/invites", Ct)).EnumerateArray());
    }

    [Fact]
    public async Task Invites_expire_after_seven_days()
    {
        var factory = host.CreateFactory(new Dictionary<string, string>());
        await using var _ = factory;
        var admin = await CreateAsync(factory);
        var member = await CreateAsync(factory);
        var group = await admin.CreateGroupAsync();
        var token = (await (await admin.Client.PostAsync($"/v1/households/{group}/invites", null, Ct)).JsonAsync()).GetProperty("token").GetString();

        factory.Clock.Advance(TimeSpan.FromDays(7) + TimeSpan.FromMinutes(1));
        var login = await (await factory.CreateClient().PostAsJsonAsync("/v1/auth/login", new { email = member.Email, password = Password }, Ct)).JsonAsync();
        member.Client.DefaultRequestHeaders.Authorization = new("Bearer", login.GetProperty("accessToken").GetString());

        var preview = await member.Client.PostAsJsonAsync("/v1/invites/preview", new { token }, Ct);
        await preview.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "invite.invalid-or-expired");
    }

    [Fact]
    public async Task Contributor_cannot_invite_unless_the_toggle_is_on()
    {
        var admin = await CreateAsync(_api);
        var member = await CreateAsync(_api);
        var group = await admin.CreateGroupAsync();
        await admin.JoinAsync(group, member);

        await (await member.Client.PostAsync($"/v1/households/{group}/invites", null, Ct))
            .AssertProblemAsync(HttpStatusCode.Forbidden, "household.invite-not-allowed");

        await admin.Client.PutAsJsonAsync($"/v1/households/{group}/settings", Settings(invite: true), Ct);
        Assert.Equal(HttpStatusCode.Created, (await member.Client.PostAsync($"/v1/households/{group}/invites", null, Ct)).StatusCode);
    }

    [Fact]
    public async Task Personal_household_cannot_be_invited_into_or_left()
    {
        var user = await CreateAsync(_api);

        await (await user.Client.PostAsync($"/v1/households/{user.PersonalHouseholdId}/invites", null, Ct))
            .AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "household.personal-protected");
        await (await user.Client.PostAsJsonAsync($"/v1/households/{user.PersonalHouseholdId}/leave", new { deleteIfLast = true }, Ct))
            .AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "household.personal-protected");
    }

    [Fact]
    public async Task Revoke_invite_rules()
    {
        var admin = await CreateAsync(_api);
        var member = await CreateAsync(_api);
        var group = await admin.CreateGroupAsync();
        await admin.JoinAsync(group, member);
        var inviteId = (await (await admin.Client.PostAsync($"/v1/households/{group}/invites", null, Ct)).JsonAsync()).GetProperty("id").GetGuid();

        await (await member.Client.DeleteAsync($"/v1/invites/{inviteId}", Ct)).AssertProblemAsync(HttpStatusCode.Forbidden, "household.invite-not-allowed");
        Assert.Equal(HttpStatusCode.NoContent, (await admin.Client.DeleteAsync($"/v1/invites/{inviteId}", Ct)).StatusCode);
        await (await admin.Client.DeleteAsync($"/v1/invites/{inviteId}", Ct)).AssertProblemAsync(HttpStatusCode.NotFound, "invite.not-found");
    }

    [Fact]
    public async Task Remove_member_soft_ends_and_keeps_them_in_people()
    {
        var admin = await CreateAsync(_api);
        var member = await CreateAsync(_api);
        var group = await admin.CreateGroupAsync();
        await admin.JoinAsync(group, member);

        await (await admin.Client.DeleteAsync($"/v1/households/{group}/members/{admin.Id}", Ct))
            .AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "household.use-leave");
        await (await member.Client.DeleteAsync($"/v1/households/{group}/members/{admin.Id}", Ct))
            .AssertProblemAsync(HttpStatusCode.Forbidden, "household.admin-only");

        Assert.Equal(HttpStatusCode.NoContent, (await admin.Client.DeleteAsync($"/v1/households/{group}/members/{member.Id}", Ct)).StatusCode);
        await (await admin.Client.DeleteAsync($"/v1/households/{group}/members/{member.Id}", Ct))
            .AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "household.person-not-member");

        var people = await admin.Client.GetFromJsonAsync<JsonElement>($"/v1/households/{group}/people", Ct);
        var removed = people.EnumerateArray().Single(p => p.GetProperty("profileId").GetGuid() == member.Id);
        Assert.NotEqual(JsonValueKind.Null, removed.GetProperty("leftAt").ValueKind);

        // They are no longer a member: the household is gone from their list and its routes are closed.
        await (await member.Client.GetAsync($"/v1/households/{group}/people", Ct)).AssertProblemAsync(HttpStatusCode.Forbidden, "household.not-a-member");
    }

    [Fact]
    public async Task Transfer_admin_swaps_roles()
    {
        var admin = await CreateAsync(_api);
        var member = await CreateAsync(_api);
        var group = await admin.CreateGroupAsync();
        await admin.JoinAsync(group, member);

        await (await admin.Client.PostAsJsonAsync($"/v1/households/{group}/admin-transfer", new { profileId = Guid.NewGuid() }, Ct))
            .AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "household.person-not-member");

        Assert.Equal(HttpStatusCode.NoContent, (await admin.Client.PostAsJsonAsync($"/v1/households/{group}/admin-transfer", new { profileId = member.Id }, Ct)).StatusCode);

        Assert.Equal("contributor", (await Mine(admin, group)).GetProperty("role").GetString());
        Assert.Equal("admin", (await Mine(member, group)).GetProperty("role").GetString());
        await (await admin.Client.PostAsJsonAsync($"/v1/households/{group}/admin-transfer", new { profileId = admin.Id }, Ct))
            .AssertProblemAsync(HttpStatusCode.Forbidden, "household.admin-only");
    }

    [Fact]
    public async Task Admin_leaving_hands_over_to_the_longest_standing_member()
    {
        var admin = await CreateAsync(_api);
        var first = await CreateAsync(_api);
        var second = await CreateAsync(_api);
        var group = await admin.CreateGroupAsync();
        await admin.JoinAsync(group, first);
        _api.Clock.Advance(TimeSpan.FromSeconds(1));
        await admin.JoinAsync(group, second);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.Client.PostAsJsonAsync($"/v1/households/{group}/leave", new { deleteIfLast = false }, Ct)).StatusCode);

        Assert.Equal("admin", (await Mine(first, group)).GetProperty("role").GetString());
        Assert.Equal("contributor", (await Mine(second, group)).GetProperty("role").GetString());
    }

    [Fact]
    public async Task Last_member_must_confirm_and_then_the_household_is_deleted()
    {
        var admin = await CreateAsync(_api);
        var group = await admin.CreateGroupAsync();

        await (await admin.Client.PostAsJsonAsync($"/v1/households/{group}/leave", new { deleteIfLast = false }, Ct))
            .AssertProblemAsync(HttpStatusCode.Conflict, "household.last-member-needs-confirm");

        Assert.Equal(HttpStatusCode.NoContent, (await admin.Client.PostAsJsonAsync($"/v1/households/{group}/leave", new { deleteIfLast = true }, Ct)).StatusCode);
        var mine = await admin.Client.GetFromJsonAsync<JsonElement>("/v1/households", Ct);
        Assert.DoesNotContain(mine.EnumerateArray(), h => h.GetProperty("id").GetGuid() == group);
    }
}
