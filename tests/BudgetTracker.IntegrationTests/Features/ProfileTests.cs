using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BudgetTracker.IntegrationTests.Infrastructure;
using Xunit;
using static BudgetTracker.IntegrationTests.Infrastructure.TestUsers;

namespace BudgetTracker.IntegrationTests.Features;

public class ProfileTests(TestHost host)
{
    private readonly ApiFactory _api = host.Factory;

    private static object Update(DateTimeOffset? onboarded, string currency = "NZD", int day = 25, string? name = "Sam") => new
    {
        displayName = name,
        currency,
        budgetPeriodStartDay = day,
        monthlyBudgetTargetCents = 0,
        onboardingCompletedAt = onboarded,
    };

    [Fact]
    public async Task New_profile_is_not_onboarded_with_defaults()
    {
        var user = await CreateAsync(_api);
        var profile = await user.Client.GetFromJsonAsync<JsonElement>("/v1/profile", Ct);

        Assert.Equal(JsonValueKind.Null, profile.GetProperty("onboardingCompletedAt").ValueKind);
        Assert.Equal("USD", profile.GetProperty("currency").GetString());
        Assert.Equal(1, profile.GetProperty("budgetPeriodStartDay").GetInt32());
    }

    [Fact]
    public async Task Patch_stamps_server_time_once_and_stores_currency_on_the_personal_household()
    {
        var user = await CreateAsync(_api);

        var first = await (await user.Client.PatchAsJsonAsync("/v1/profile", Update(new DateTimeOffset(1999, 1, 1, 0, 0, 0, TimeSpan.Zero)), Ct)).JsonAsync();
        var stamped = first.GetProperty("onboardingCompletedAt").GetDateTimeOffset();
        Assert.Equal(_api.Clock.GetUtcNow(), stamped);
        Assert.Equal("Sam", first.GetProperty("displayName").GetString());

        // Null never un-onboards, and a later value never moves the stamp.
        var second = await (await user.Client.PatchAsJsonAsync("/v1/profile", Update(null, "EUR", 10, null), Ct)).JsonAsync();
        Assert.Equal(stamped, second.GetProperty("onboardingCompletedAt").GetDateTimeOffset());
        Assert.Equal(JsonValueKind.Null, second.GetProperty("displayName").ValueKind);

        var personal = (await user.Client.GetFromJsonAsync<JsonElement>("/v1/households", Ct)).EnumerateArray()
            .Single(h => h.GetProperty("isPersonal").GetBoolean());
        Assert.Equal("EUR", personal.GetProperty("currency").GetString());
        Assert.Equal(10, personal.GetProperty("periodStartDay").GetInt32());
    }

    [Fact]
    public async Task Goal_emails_are_off_by_default_and_optional_on_patch()
    {
        var user = await CreateAsync(_api);
        var profile = await user.Client.GetFromJsonAsync<JsonElement>("/v1/profile", Ct);
        Assert.False(profile.GetProperty("goalEmailsEnabled").GetBoolean());

        var on = await (await user.Client.PatchAsJsonAsync("/v1/profile", new
        {
            displayName = "Sam",
            currency = "NZD",
            budgetPeriodStartDay = 1,
            monthlyBudgetTargetCents = 0,
            onboardingCompletedAt = (DateTimeOffset?)null,
            goalEmailsEnabled = true,
        }, Ct)).JsonAsync();
        Assert.True(on.GetProperty("goalEmailsEnabled").GetBoolean());

        // A client that doesn't send the field leaves it as it is.
        var kept = await (await user.Client.PatchAsJsonAsync("/v1/profile", Update(null), Ct)).JsonAsync();
        Assert.True(kept.GetProperty("goalEmailsEnabled").GetBoolean());
    }

    [Theory]
    [InlineData("NZDX", 1)]
    [InlineData("NZD", 29)]
    [InlineData("NZD", 0)]
    public async Task Patch_validates(string currency, int day)
    {
        var user = await CreateAsync(_api);
        var response = await user.Client.PatchAsJsonAsync("/v1/profile", Update(null, currency, day), Ct);
        await response.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "validation.failed");
    }

    [Fact]
    public async Task A_user_id_in_the_body_is_ignored()
    {
        var user = await CreateAsync(_api);
        var other = await CreateAsync(_api);

        var response = await user.Client.PatchAsJsonAsync("/v1/profile", new
        {
            userId = other.Id,
            id = other.Id,
            displayName = "Me",
            currency = "NZD",
            budgetPeriodStartDay = 1,
            monthlyBudgetTargetCents = 0,
            onboardingCompletedAt = (DateTimeOffset?)null,
        }, Ct);

        Assert.Equal(user.Id, (await response.JsonAsync()).GetProperty("id").GetGuid());
        var theirs = await other.Client.GetFromJsonAsync<JsonElement>("/v1/profile", Ct);
        Assert.Equal(JsonValueKind.Null, theirs.GetProperty("displayName").ValueKind);
    }
}
