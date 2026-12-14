using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace BudgetTracker.IntegrationTests.Infrastructure;

/// <summary>A signed-in test user with an authorized client and their Personal household.</summary>
public sealed record TestUser(Guid Id, string Email, string Password, HttpClient Client, string RefreshToken, Guid PersonalHouseholdId);

public static partial class TestUsers
{
    public const string Password = "correct horse battery";

    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static string NewEmail(string prefix = "user") => $"{prefix}-{Guid.NewGuid():N}@example.test";

    /// <summary>Registers, follows the emailed confirmation link, and returns a signed-in user.</summary>
    public static async Task<TestUser> CreateAsync(ApiFactory factory, string? email = null)
    {
        email ??= NewEmail();
        var anon = factory.CreateClient();

        var registered = await anon.PostAsJsonAsync("/v1/auth/register", new { email, password = Password, timeZone = "Pacific/Auckland" }, Ct);
        Assert.Equal(HttpStatusCode.Accepted, registered.StatusCode);

        var (userId, token) = ConfirmationLink(factory, email);
        var confirmed = await anon.PostAsJsonAsync("/v1/auth/confirm-email", new { userId, token }, Ct);
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        var tokens = await confirmed.Content.ReadFromJsonAsync<JsonElement>(Ct);

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.GetProperty("accessToken").GetString());

        var households = await client.GetFromJsonAsync<JsonElement>("/v1/households", Ct);
        var personal = households.EnumerateArray().Single(h => h.GetProperty("isPersonal").GetBoolean()).GetProperty("id").GetGuid();

        return new TestUser(userId, email, Password, client, tokens.GetProperty("refreshToken").GetString()!, personal);
    }

    /// <summary>
    /// Moves the host's clock and signs the user in again, since access tokens only live 15 minutes. Use a host of
    /// your own (<see cref="TestHost.CreateFactory"/>) so the shared clock never moves under other tests.
    /// </summary>
    public static async Task AdvanceAsync(this ApiFactory factory, TimeSpan by, params TestUser[] users)
    {
        factory.Clock.Advance(by);
        foreach (var user in users)
        {
            var login = await factory.CreateClient().PostAsJsonAsync("/v1/auth/login", new { email = user.Email, password = user.Password }, Ct);
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
            var token = (await login.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("accessToken").GetString();
            user.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
    }

    public static (Guid UserId, string Token) ConfirmationLink(ApiFactory factory, string email) =>
        LinkFrom(factory, email, "confirm-email");

    public static (Guid UserId, string Token) ResetLink(ApiFactory factory, string email) =>
        LinkFrom(factory, email, "reset-password");

    private static (Guid UserId, string Token) LinkFrom(ApiFactory factory, string email, string page)
    {
        var message = factory.Emails.To(email).Last(m => m.TextBody.Contains($"/{page}?", StringComparison.Ordinal));
        var match = LinkPattern().Match(message.TextBody);
        Assert.True(match.Success, "The email should contain a link with userId and token.");
        return (Guid.Parse(match.Groups["user"].Value), match.Groups["token"].Value);
    }

    /// <summary>Creates a group with this user as Admin; returns its id.</summary>
    public static async Task<Guid> CreateGroupAsync(this TestUser user, string name = "Flat")
    {
        var response = await user.Client.PostAsJsonAsync("/v1/households", new { name, currency = "NZD", periodStartDay = 1, timeZone = "Pacific/Auckland" }, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
    }

    /// <summary>Invites <paramref name="other"/> into <paramref name="householdId"/> (as the Admin) and accepts.</summary>
    public static async Task JoinAsync(this TestUser admin, Guid householdId, TestUser other)
    {
        var invite = await admin.Client.PostAsync($"/v1/households/{householdId}/invites", null, Ct);
        Assert.Equal(HttpStatusCode.Created, invite.StatusCode);
        var token = (await invite.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("token").GetString();
        var accepted = await other.Client.PostAsJsonAsync("/v1/invites/accept", new { token }, Ct);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
    }

    /// <summary>Reads a problem+json body and returns its stable code.</summary>
    public static async Task<string?> CodeAsync(this HttpResponseMessage response)
    {
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        return body.GetProperty("code").GetString();
    }

    public static async Task AssertProblemAsync(this HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, await response.CodeAsync());
    }

    public static Task<JsonElement> JsonAsync(this HttpResponseMessage response) =>
        response.Content.ReadFromJsonAsync<JsonElement>(Ct);

    [GeneratedRegex(@"userId=(?<user>[0-9a-fA-F-]{36})&token=(?<token>[A-Za-z0-9_\-]+)")]
    private static partial Regex LinkPattern();
}
