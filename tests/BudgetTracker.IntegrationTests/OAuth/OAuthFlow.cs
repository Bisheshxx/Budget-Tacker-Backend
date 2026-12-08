using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BudgetTracker.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Xunit;
using static BudgetTracker.IntegrationTests.Infrastructure.TestUsers;

namespace BudgetTracker.IntegrationTests.OAuth;

/// <summary>Drives the OAuth flow the way Claude and the consent page do, against one host.</summary>
public sealed class OAuthFlow(ApiFactory api)
{
    public const string Redirect = "http://localhost:4567/callback";

    public ApiFactory Api => api;

    /// <summary>A client that does not follow redirects, so tests can read the Location.</summary>
    public HttpClient Anonymous() => api.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    public static (string Verifier, string Challenge) NewPkce()
    {
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(48));
        return (verifier, Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))));
    }

    public async Task<HttpResponseMessage> RegisterRawAsync(object body) =>
        await Anonymous().PostAsJsonAsync("/oauth/register", body, Ct);

    /// <summary>Registers a public client (PKCE only) with <see cref="Redirect"/>.</summary>
    public async Task<string> RegisterAsync(string redirect = Redirect)
    {
        var response = await RegisterRawAsync(new { redirect_uris = new[] { redirect }, client_name = "Claude" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.JsonAsync()).GetProperty("client_id").GetString()!;
    }

    public static string AuthorizeQuery(string clientId, string challenge, string state = "xyz", string redirect = Redirect) =>
        QueryHelpers.AddQueryString("/oauth/authorize", new Dictionary<string, string?>
        {
            ["response_type"] = "code",
            ["client_id"] = clientId,
            ["redirect_uri"] = redirect,
            ["code_challenge"] = challenge,
            ["code_challenge_method"] = "S256",
            ["state"] = state,
            ["resource"] = ApiFactory.PublicBaseUrl + "/mcp",
        });

    /// <summary>The consent page's decision; returns the URL the browser is sent to.</summary>
    public static async Task<Uri> DecideAsync(TestUser user, string clientId, string challenge, bool approve, string state = "xyz", string redirect = Redirect)
    {
        var response = await user.Client.PostAsJsonAsync("/v1/auth/oauth/authorizations", new
        {
            responseType = "code",
            clientId,
            redirectUri = redirect,
            codeChallenge = challenge,
            codeChallengeMethod = "S256",
            state,
            resource = ApiFactory.PublicBaseUrl + "/mcp",
            approve,
        }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
        return new Uri((await response.JsonAsync()).GetProperty("redirectTo").GetString()!);
    }

    /// <summary>Authorize (through the API's redirect to the consent page), approve, and return the code.</summary>
    public async Task<string> CodeAsync(TestUser user, string clientId, string challenge)
    {
        var authorize = await Anonymous().GetAsync(AuthorizeQuery(clientId, challenge), Ct);
        Assert.Equal(HttpStatusCode.Redirect, authorize.StatusCode);
        Assert.StartsWith(ApiFactory.AllowedOrigin + "/oauth/consent?", authorize.Headers.Location!.ToString(), StringComparison.Ordinal);

        var landing = await DecideAsync(user, clientId, challenge, approve: true);
        var query = QueryHelpers.ParseQuery(landing.Query);
        Assert.Equal("xyz", query["state"].ToString());
        Assert.Equal(ApiFactory.PublicBaseUrl, query["iss"].ToString());
        return query["code"].ToString();
    }

    public async Task<HttpResponseMessage> TokenAsync(Dictionary<string, string> form) =>
        await Anonymous().PostAsync("/oauth/token", new FormUrlEncodedContent(form), Ct);

    public Task<HttpResponseMessage> ExchangeAsync(string clientId, string code, string verifier, string redirect = Redirect) =>
        TokenAsync(new()
        {
            ["grant_type"] = "authorization_code",
            ["client_id"] = clientId,
            ["code"] = code,
            ["redirect_uri"] = redirect,
            ["code_verifier"] = verifier,
            ["resource"] = ApiFactory.PublicBaseUrl + "/mcp",
        });

    public Task<HttpResponseMessage> RefreshAsync(string clientId, string refreshToken) =>
        TokenAsync(new() { ["grant_type"] = "refresh_token", ["client_id"] = clientId, ["refresh_token"] = refreshToken });

    /// <summary>The whole flow for a new public client: returns the client id and the token response.</summary>
    public async Task<(string ClientId, JsonElement Tokens)> SignInAsync(TestUser user)
    {
        var clientId = await RegisterAsync();
        var (verifier, challenge) = NewPkce();
        var code = await CodeAsync(user, clientId, challenge);
        var response = await ExchangeAsync(clientId, code, verifier);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        return (clientId, await response.JsonAsync());
    }

    public HttpClient WithBearer(string accessToken)
    {
        var client = api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    public static async Task<string?> OAuthErrorAsync(HttpResponseMessage response, HttpStatusCode status)
    {
        Assert.Equal(status, response.StatusCode);
        return (await response.JsonAsync()).GetProperty("error").GetString();
    }

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
