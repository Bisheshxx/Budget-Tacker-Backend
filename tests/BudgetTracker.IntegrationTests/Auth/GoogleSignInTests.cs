using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using BudgetTracker.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static BudgetTracker.IntegrationTests.Infrastructure.TestUsers;

namespace BudgetTracker.IntegrationTests.Auth;

/// <summary>
/// The real Google handler (PKCE, state, correlation cookie) against a fake Google backchannel. The authorization
/// code a test sends to the callback is the base64url JSON of the Google profile it wants; the fake token endpoint
/// echoes it back as the access token and the fake userinfo endpoint decodes it.
/// </summary>
public sealed class GoogleSignInTests(TestHost host) : IAsyncDisposable
{
    private const string Callback = ApiFactory.AllowedOrigin + "/auth/callback";

    private readonly ApiFactory _api = host.CreateFactory(
        new Dictionary<string, string>
        {
            ["Authentication:Google:ClientId"] = "test-client.apps.googleusercontent.com",
            ["Authentication:Google:ClientSecret"] = "test-client-secret",
        },
        services => services.PostConfigure<GoogleOptions>(GoogleDefaults.AuthenticationScheme, o => o.Backchannel = new HttpClient(new FakeGoogle())));

    public ValueTask DisposeAsync() => _api.DisposeAsync();

    private HttpClient Browser() => _api.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = false });

    private static object Profile(string email, bool verified = true, string? sub = null) =>
        new { sub = sub ?? "g-" + Guid.NewGuid().ToString("N"), email, email_verified = verified, name = "Test Person" };

    /// <summary>Start, then come back from "Google" with the given profile, carrying the correlation cookie like a browser.</summary>
    private async Task<HttpResponseMessage> SignInAsync(object? profile, string redirectTo = Callback, string? timeZone = null, string? error = null)
    {
        var browser = Browser();
        var query = $"/v1/auth/google/start?redirectTo={Uri.EscapeDataString(redirectTo)}" + (timeZone is null ? "" : $"&timeZone={Uri.EscapeDataString(timeZone)}");
        var start = await browser.GetAsync(query, Ct);
        Assert.Equal(HttpStatusCode.Found, start.StatusCode);
        var state = QueryHelpers.ParseQuery(start.Headers.Location!.Query)["state"].ToString();
        var cookies = start.Headers.GetValues("Set-Cookie").Select(c => c.Split(';')[0]);

        var callback = error is not null
            ? $"/v1/auth/google/callback?error={error}&state={Uri.EscapeDataString(state)}"
            : $"/v1/auth/google/callback?code={Encode(profile!)}&state={Uri.EscapeDataString(state)}";
        var request = new HttpRequestMessage(HttpMethod.Get, callback);
        request.Headers.Add("Cookie", string.Join("; ", cookies));
        return await browser.SendAsync(request, Ct);
    }

    private static Dictionary<string, string> Query(HttpResponseMessage redirect)
    {
        Assert.Equal(HttpStatusCode.Redirect, redirect.StatusCode);
        var location = redirect.Headers.Location!;
        Assert.StartsWith(Callback + "?", location.ToString(), StringComparison.Ordinal);
        return QueryHelpers.ParseQuery(location.Query).ToDictionary(p => p.Key, p => p.Value.ToString());
    }

    private async Task<HttpResponseMessage> ExchangeAsync(string code) =>
        await _api.CreateClient().PostAsJsonAsync("/v1/auth/exchange", new { code }, Ct);

    [Fact]
    public async Task Start_redirects_to_google_with_pkce_and_only_a_scoped_correlation_cookie()
    {
        var start = await Browser().GetAsync($"/v1/auth/google/start?redirectTo={Uri.EscapeDataString(Callback)}", Ct);

        Assert.Equal(HttpStatusCode.Found, start.StatusCode);
        var location = start.Headers.Location!;
        Assert.Equal("accounts.google.com", location.Host);
        var query = QueryHelpers.ParseQuery(location.Query);
        Assert.Equal("test-client.apps.googleusercontent.com", query["client_id"].ToString());
        Assert.Equal("http://localhost/v1/auth/google/callback", query["redirect_uri"].ToString());
        Assert.Equal("S256", query["code_challenge_method"].ToString());
        Assert.Contains("email", query["scope"].ToString(), StringComparison.Ordinal);
        Assert.False(string.IsNullOrEmpty(query["state"]));

        var cookie = Assert.Single(start.Headers.GetValues("Set-Cookie"));
        Assert.StartsWith(".AspNetCore.Correlation.", cookie, StringComparison.Ordinal);
        Assert.Contains("path=/v1/auth/google", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("https://evil.example/auth/callback")]
    [InlineData("/auth/callback")]
    [InlineData("javascript:alert(1)")]
    [InlineData("http://attacker@localhost:3000/auth/callback")]
    [InlineData("http://localhost:3001/auth/callback")]
    [InlineData("")]
    public async Task Start_refuses_a_redirect_outside_the_allow_list(string redirectTo)
    {
        var response = await Browser().GetAsync($"/v1/auth/google/start?redirectTo={Uri.EscapeDataString(redirectTo)}", Ct);

        await response.AssertProblemAsync(HttpStatusCode.BadRequest, "auth.redirect-not-allowed");
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task Start_without_a_google_client_configured_is_404()
    {
        var response = await host.Factory.CreateClient().GetAsync($"/v1/auth/google/start?redirectTo={Uri.EscapeDataString(Callback)}", Ct);

        await response.AssertProblemAsync(HttpStatusCode.NotFound, "auth.provider-not-configured");
    }

    [Fact]
    public async Task First_sign_in_creates_the_account_and_the_code_trades_once_for_tokens()
    {
        var email = NewEmail("google");
        var profile = Profile(email);

        var callback = await SignInAsync(profile, timeZone: "Pacific/Auckland");

        // No auth or session cookie: at most the correlation cookie is cleared.
        foreach (var cookie in callback.Headers.TryGetValues("Set-Cookie", out var values) ? values : [])
        {
            Assert.StartsWith(".AspNetCore.Correlation.", cookie, StringComparison.Ordinal);
        }

        var code = Query(callback)["code"];
        var exchanged = await ExchangeAsync(code);
        Assert.Equal(HttpStatusCode.OK, exchanged.StatusCode);
        var tokens = await exchanged.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(email, tokens.GetProperty("user").GetProperty("email").GetString());
        Assert.False(string.IsNullOrEmpty(tokens.GetProperty("refreshToken").GetString()));

        var client = _api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.GetProperty("accessToken").GetString());
        var me = await client.GetFromJsonAsync<JsonElement>("/v1/profile", Ct);
        Assert.Equal(email, me.GetProperty("email").GetString());
        var personal = (await client.GetFromJsonAsync<JsonElement>("/v1/households", Ct)).EnumerateArray().Single();
        Assert.True(personal.GetProperty("isPersonal").GetBoolean());
        Assert.Equal("Pacific/Auckland", personal.GetProperty("timeZone").GetString());
        Assert.Empty(_api.Emails.To(email));

        // Single use.
        await (await ExchangeAsync(code)).AssertProblemAsync(HttpStatusCode.Unauthorized, "auth.exchange-code-invalid");

        // Signing in again finds the same account.
        var again = await ExchangeAsync(Query(await SignInAsync(profile))["code"]);
        var againUser = (await again.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("user").GetProperty("id").GetGuid();
        Assert.Equal(tokens.GetProperty("user").GetProperty("id").GetGuid(), againUser);
    }

    [Fact]
    public async Task A_confirmed_password_account_with_the_same_email_is_linked()
    {
        var existing = await CreateAsync(_api);

        var code = Query(await SignInAsync(Profile(existing.Email)))["code"];
        var tokens = await (await ExchangeAsync(code)).Content.ReadFromJsonAsync<JsonElement>(Ct);

        Assert.Equal(existing.Id, tokens.GetProperty("user").GetProperty("id").GetGuid());

        // The password still works too.
        var login = await _api.CreateClient().PostAsJsonAsync("/v1/auth/login", new { email = existing.Email, password = existing.Password }, Ct);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task An_unconfirmed_account_with_the_same_email_is_not_taken_over()
    {
        var email = NewEmail("squatted");
        await _api.CreateClient().PostAsJsonAsync("/v1/auth/register", new { email, password = "someone-elses-password" }, Ct);

        var query = Query(await SignInAsync(Profile(email)));

        Assert.Equal("auth.external-login-failed", query["error"]);
        Assert.False(query.ContainsKey("code"));
    }

    [Fact]
    public async Task An_email_google_has_not_verified_is_refused()
    {
        var query = Query(await SignInAsync(Profile(NewEmail("unverified"), verified: false)));

        Assert.Equal("auth.external-login-failed", query["error"]);
    }

    [Fact]
    public async Task Cancelling_at_google_returns_an_error_to_the_frontend()
    {
        var query = Query(await SignInAsync(profile: null, error: "access_denied"));

        Assert.Equal("auth.external-login-failed", query["error"]);
    }

    [Fact]
    public async Task A_callback_without_the_correlation_cookie_is_refused()
    {
        var start = await Browser().GetAsync($"/v1/auth/google/start?redirectTo={Uri.EscapeDataString(Callback)}", Ct);
        var state = QueryHelpers.ParseQuery(start.Headers.Location!.Query)["state"].ToString();

        var callback = await Browser().GetAsync($"/v1/auth/google/callback?code={Encode(Profile(NewEmail()))}&state={Uri.EscapeDataString(state)}", Ct);

        Assert.Equal("auth.external-login-failed", Query(callback)["error"]);
    }

    [Fact]
    public async Task A_code_expires_after_sixty_seconds()
    {
        var code = Query(await SignInAsync(Profile(NewEmail("slow"))))["code"];

        _api.Clock.Advance(TimeSpan.FromSeconds(61));

        await (await ExchangeAsync(code)).AssertProblemAsync(HttpStatusCode.Unauthorized, "auth.exchange-code-invalid");
    }

    [Theory]
    [InlineData("not-a-real-code")]
    [InlineData("")]
    public async Task An_unknown_code_is_401(string code) =>
        await (await ExchangeAsync(code)).AssertProblemAsync(HttpStatusCode.Unauthorized, "auth.exchange-code-invalid");

    private static string Encode(object profile) => WebEncoders.Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(profile));

    /// <summary>Google's token and userinfo endpoints.</summary>
    private sealed class FakeGoogle : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Post)
            {
                var form = QueryHelpers.ParseQuery(await request.Content!.ReadAsStringAsync(cancellationToken));
                Assert.Equal("test-client-secret", form["client_secret"].ToString());
                Assert.False(string.IsNullOrEmpty(form["code_verifier"]), "PKCE verifier must be sent");
                return Json(new { access_token = form["code"].ToString(), token_type = "Bearer", expires_in = 3600 });
            }

            var profile = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(request.Headers.Authorization!.Parameter!));
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(profile, Encoding.UTF8, "application/json") };
        }

        private static HttpResponseMessage Json(object body) => new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };
    }
}
