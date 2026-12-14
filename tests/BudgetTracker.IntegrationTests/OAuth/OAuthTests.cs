using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using BudgetTracker.IntegrationTests.Infrastructure;
using BudgetTracker.IntegrationTests.Mcp;
using Microsoft.AspNetCore.WebUtilities;
using Xunit;
using static BudgetTracker.IntegrationTests.Infrastructure.TestUsers;

namespace BudgetTracker.IntegrationTests.OAuth;

public class OAuthTests(TestHost host)
{
    private static readonly string[] ClaudeRedirects = ["https://claude.ai/api/mcp/auth_callback"];

    private readonly OAuthFlow _flow = new(host.Factory);

    // ---- discovery ----------------------------------------------------------

    [Fact]
    public async Task A_401_from_mcp_points_at_the_resource_metadata()
    {
        var response = await _flow.Anonymous().PostAsJsonAsync("/mcp", new { jsonrpc = "2.0", id = 1, method = "tools/list" }, Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(
            "Bearer resource_metadata=\"http://localhost/.well-known/oauth-protected-resource/mcp\"",
            response.Headers.WwwAuthenticate.ToString());
    }

    [Theory]
    [InlineData("/.well-known/oauth-protected-resource/mcp")]
    [InlineData("/.well-known/oauth-protected-resource")]
    public async Task The_resource_metadata_names_mcp_and_this_server(string path)
    {
        var metadata = await (await _flow.Anonymous().GetAsync(path, Ct)).JsonAsync();

        Assert.Equal("http://localhost/mcp", metadata.GetProperty("resource").GetString());
        Assert.Equal("http://localhost", metadata.GetProperty("authorization_servers")[0].GetString());
    }

    [Fact]
    public async Task The_server_metadata_lists_the_endpoints()
    {
        var metadata = await (await _flow.Anonymous().GetAsync("/.well-known/oauth-authorization-server", Ct)).JsonAsync();

        Assert.Equal("http://localhost", metadata.GetProperty("issuer").GetString());
        Assert.Equal("http://localhost/oauth/authorize", metadata.GetProperty("authorization_endpoint").GetString());
        Assert.Equal("http://localhost/oauth/token", metadata.GetProperty("token_endpoint").GetString());
        Assert.Equal("http://localhost/oauth/register", metadata.GetProperty("registration_endpoint").GetString());
        Assert.Equal("S256", Assert.Single(metadata.GetProperty("code_challenge_methods_supported").EnumerateArray()).GetString());
    }

    // ---- registration -------------------------------------------------------

    [Fact]
    public async Task Registration_creates_a_public_client_by_default()
    {
        var response = await _flow.RegisterRawAsync(new { redirect_uris = ClaudeRedirects, client_name = "Claude" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var client = await response.JsonAsync();
        Assert.False(string.IsNullOrEmpty(client.GetProperty("client_id").GetString()));
        Assert.Equal("none", client.GetProperty("token_endpoint_auth_method").GetString());
        Assert.False(client.TryGetProperty("client_secret", out _));
    }

    [Theory]
    [InlineData("http://evil.example/callback", "invalid_redirect_uri")]
    [InlineData("https://claude.ai/cb#frag", "invalid_redirect_uri")]
    public async Task Registration_refuses_unsafe_redirects(string redirect, string error)
    {
        var response = await _flow.RegisterRawAsync(new { redirect_uris = new[] { redirect } });

        Assert.Equal(error, await OAuthFlow.OAuthErrorAsync(response, HttpStatusCode.BadRequest));
    }

    [Fact]
    public async Task Registration_needs_a_redirect_and_a_supported_auth_method()
    {
        Assert.Equal("invalid_redirect_uri", await OAuthFlow.OAuthErrorAsync(await _flow.RegisterRawAsync(new { client_name = "x" }), HttpStatusCode.BadRequest));
        Assert.Equal(
            "invalid_client_metadata",
            await OAuthFlow.OAuthErrorAsync(
                await _flow.RegisterRawAsync(new { redirect_uris = new[] { OAuthFlow.Redirect }, token_endpoint_auth_method = "private_key_jwt" }),
                HttpStatusCode.BadRequest));
    }

    // ---- authorize ----------------------------------------------------------

    [Fact]
    public async Task Authorize_sends_a_valid_request_to_the_consent_page_unchanged()
    {
        var clientId = await _flow.RegisterAsync();
        var (_, challenge) = OAuthFlow.NewPkce();
        var query = OAuthFlow.AuthorizeQuery(clientId, challenge);

        var response = await _flow.Anonymous().GetAsync(query, Ct);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(ApiFactory.AllowedOrigin + "/oauth/consent" + query[query.IndexOf('?', StringComparison.Ordinal)..], response.Headers.Location!.ToString());
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task Authorize_never_redirects_for_an_unknown_client_or_redirect()
    {
        var clientId = await _flow.RegisterAsync();
        var (_, challenge) = OAuthFlow.NewPkce();

        var unknownClient = await _flow.Anonymous().GetAsync(OAuthFlow.AuthorizeQuery("nope", challenge), Ct);
        var wrongRedirect = await _flow.Anonymous().GetAsync(OAuthFlow.AuthorizeQuery(clientId, challenge, redirect: "https://evil.example/cb"), Ct);

        Assert.Equal("invalid_client", await OAuthFlow.OAuthErrorAsync(unknownClient, HttpStatusCode.Unauthorized));
        Assert.Null(unknownClient.Headers.Location);
        Assert.Equal("invalid_redirect_uri", await OAuthFlow.OAuthErrorAsync(wrongRedirect, HttpStatusCode.BadRequest));
        Assert.Null(wrongRedirect.Headers.Location);
    }

    [Fact]
    public async Task Authorize_returns_other_errors_to_the_client()
    {
        var clientId = await _flow.RegisterAsync();
        var withoutPkce = OAuthFlow.AuthorizeQuery(clientId, "not-a-challenge");

        var response = await _flow.Anonymous().GetAsync(withoutPkce, Ct);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!;
        Assert.StartsWith(OAuthFlow.Redirect + "?", location.ToString(), StringComparison.Ordinal);
        var query = QueryHelpers.ParseQuery(location.Query);
        Assert.Equal("invalid_request", query["error"].ToString());
        Assert.Equal("xyz", query["state"].ToString());
    }

    [Fact]
    public async Task A_loopback_client_may_come_back_on_another_port()
    {
        var clientId = await _flow.RegisterAsync("http://127.0.0.1:1111/callback");
        var (_, challenge) = OAuthFlow.NewPkce();

        var response = await _flow.Anonymous().GetAsync(OAuthFlow.AuthorizeQuery(clientId, challenge, redirect: "http://127.0.0.1:2222/callback"), Ct);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith(ApiFactory.AllowedOrigin + "/oauth/consent?", response.Headers.Location!.ToString(), StringComparison.Ordinal);
    }

    // ---- consent ------------------------------------------------------------

    [Fact]
    public async Task The_consent_page_can_show_who_is_asking()
    {
        var user = await CreateAsync(_flow.Api);
        var clientId = await _flow.RegisterAsync();
        var (_, challenge) = OAuthFlow.NewPkce();
        var query = OAuthFlow.AuthorizeQuery(clientId, challenge);

        var details = await user.Client.GetFromJsonAsync<System.Text.Json.JsonElement>(
            "/v1/auth/oauth/authorization" + query[query.IndexOf('?', StringComparison.Ordinal)..], Ct);

        Assert.Equal("Claude", details.GetProperty("clientName").GetString());
        Assert.Equal(OAuthFlow.Redirect, details.GetProperty("redirectUri").GetString());
    }

    [Fact]
    public async Task The_consent_endpoints_need_a_signed_in_user()
    {
        var response = await _flow.Anonymous().PostAsJsonAsync("/v1/auth/oauth/authorizations", new { clientId = "x", approve = true }, Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Denying_sends_access_denied_back_to_the_client()
    {
        var user = await CreateAsync(_flow.Api);
        var clientId = await _flow.RegisterAsync();
        var (_, challenge) = OAuthFlow.NewPkce();

        var landing = await OAuthFlow.DecideAsync(user, clientId, challenge, approve: false);

        var query = QueryHelpers.ParseQuery(landing.Query);
        Assert.Equal("access_denied", query["error"].ToString());
        Assert.Equal("xyz", query["state"].ToString());
        Assert.False(query.ContainsKey("code"));
    }

    [Fact]
    public async Task A_bad_client_at_consent_is_a_problem_not_a_redirect()
    {
        var user = await CreateAsync(_flow.Api);
        var (_, challenge) = OAuthFlow.NewPkce();

        var response = await user.Client.PostAsJsonAsync("/v1/auth/oauth/authorizations", new
        {
            responseType = "code", clientId = "nope", redirectUri = OAuthFlow.Redirect, codeChallenge = challenge, codeChallengeMethod = "S256", approve = true,
        }, Ct);

        await response.AssertProblemAsync(HttpStatusCode.BadRequest, "oauth.invalid-client");
    }

    // ---- token: authorization code ------------------------------------------

    [Fact]
    public async Task The_full_flow_gives_a_token_that_works_on_mcp_for_that_user()
    {
        // A host that refuses the app's own tokens at /mcp, as in production: only the OAuth token can get in.
        await using var strict = host.CreateFactory(new Dictionary<string, string> { ["Mcp:AcceptApiTokens"] = "false" });
        var flow = new OAuthFlow(strict);
        var user = await CreateAsync(strict);

        var (_, tokens) = await flow.SignInAsync(user);

        Assert.Equal("Bearer", tokens.GetProperty("token_type").GetString());
        Assert.Equal(900, tokens.GetProperty("expires_in").GetInt32());
        await using var mcp = await McpTestClient.ConnectAsync(flow.WithBearer(tokens.GetProperty("access_token").GetString()!));
        var created = (await mcp.CallAsync("create_transaction", new
        {
            householdId = user.PersonalHouseholdId, type = "expense", amountCents = 450, transactionDate = "2026-11-17", note = "Coffee",
        })).Ok();
        Assert.Equal(user.Id, created.GetProperty("createdBy").GetGuid());
    }

    [Fact]
    public async Task An_oauth_token_cannot_call_the_rest_api()
    {
        var user = await CreateAsync(_flow.Api);
        var (_, tokens) = await _flow.SignInAsync(user);

        var response = await _flow.WithBearer(tokens.GetProperty("access_token").GetString()!).GetAsync("/v1/households", Ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task A_code_needs_the_right_verifier_and_works_once()
    {
        var user = await CreateAsync(_flow.Api);
        var clientId = await _flow.RegisterAsync();
        var (verifier, challenge) = OAuthFlow.NewPkce();

        var wrongVerifier = await _flow.ExchangeAsync(clientId, await _flow.CodeAsync(user, clientId, challenge), OAuthFlow.NewPkce().Verifier);
        Assert.Equal("invalid_grant", await OAuthFlow.OAuthErrorAsync(wrongVerifier, HttpStatusCode.BadRequest));

        var code = await _flow.CodeAsync(user, clientId, challenge);
        Assert.Equal(HttpStatusCode.OK, (await _flow.ExchangeAsync(clientId, code, verifier)).StatusCode);
        var again = await _flow.ExchangeAsync(clientId, code, verifier);
        Assert.Equal("invalid_grant", await OAuthFlow.OAuthErrorAsync(again, HttpStatusCode.BadRequest));
    }

    [Fact]
    public async Task A_code_is_bound_to_its_client_and_redirect()
    {
        var user = await CreateAsync(_flow.Api);
        var clientId = await _flow.RegisterAsync();
        var otherClient = await _flow.RegisterAsync();
        var (verifier, challenge) = OAuthFlow.NewPkce();

        var stolen = await _flow.ExchangeAsync(otherClient, await _flow.CodeAsync(user, clientId, challenge), verifier);
        var wrongRedirect = await _flow.ExchangeAsync(clientId, await _flow.CodeAsync(user, clientId, challenge), verifier, "http://localhost:9999/elsewhere");

        Assert.Equal("invalid_grant", await OAuthFlow.OAuthErrorAsync(stolen, HttpStatusCode.BadRequest));
        Assert.Equal("invalid_grant", await OAuthFlow.OAuthErrorAsync(wrongRedirect, HttpStatusCode.BadRequest));
    }

    [Fact]
    public async Task A_code_expires_after_a_minute()
    {
        await using var own = host.CreateFactory(new Dictionary<string, string>());
        var flow = new OAuthFlow(own);
        var user = await CreateAsync(own);
        var clientId = await flow.RegisterAsync();
        var (verifier, challenge) = OAuthFlow.NewPkce();
        var code = await flow.CodeAsync(user, clientId, challenge);

        own.Clock.Advance(TimeSpan.FromSeconds(61));

        Assert.Equal("invalid_grant", await OAuthFlow.OAuthErrorAsync(await flow.ExchangeAsync(clientId, code, verifier), HttpStatusCode.BadRequest));
    }

    [Fact]
    public async Task Unknown_grant_types_are_refused()
    {
        var response = await _flow.TokenAsync(new() { ["grant_type"] = "password", ["client_id"] = "x" });

        Assert.Equal("unsupported_grant_type", await OAuthFlow.OAuthErrorAsync(response, HttpStatusCode.BadRequest));
    }

    // ---- token: refresh -----------------------------------------------------

    [Fact]
    public async Task Refresh_rotates_and_detects_reuse()
    {
        var user = await CreateAsync(_flow.Api);
        var (clientId, tokens) = await _flow.SignInAsync(user);
        var first = tokens.GetProperty("refresh_token").GetString()!;

        var rotated = await _flow.RefreshAsync(clientId, first);
        Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);
        var second = (await rotated.JsonAsync()).GetProperty("refresh_token").GetString()!;

        // Replaying the first token revokes the whole family, including the one just issued.
        Assert.Equal("invalid_grant", await OAuthFlow.OAuthErrorAsync(await _flow.RefreshAsync(clientId, first), HttpStatusCode.BadRequest));
        Assert.Equal("invalid_grant", await OAuthFlow.OAuthErrorAsync(await _flow.RefreshAsync(clientId, second), HttpStatusCode.BadRequest));
    }

    [Fact]
    public async Task Refreshed_tokens_keep_the_mcp_audience()
    {
        var user = await CreateAsync(_flow.Api);
        var (clientId, tokens) = await _flow.SignInAsync(user);

        var refreshed = await (await _flow.RefreshAsync(clientId, tokens.GetProperty("refresh_token").GetString()!)).JsonAsync();
        var client = _flow.WithBearer(refreshed.GetProperty("access_token").GetString()!);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/v1/households", Ct)).StatusCode);
        await using var mcp = await McpTestClient.ConnectAsync(client);
        (await mcp.CallAsync("list_households", new { })).Ok();
    }

    [Fact]
    public async Task App_and_oauth_refresh_tokens_do_not_cross_over()
    {
        var user = await CreateAsync(_flow.Api);
        var (clientId, tokens) = await _flow.SignInAsync(user);

        var appTokenAtOAuth = await _flow.RefreshAsync(clientId, user.RefreshToken);
        var oauthTokenAtApp = await _flow.Anonymous().PostAsJsonAsync("/v1/auth/refresh", new { refreshToken = tokens.GetProperty("refresh_token").GetString() }, Ct);
        var otherClient = await _flow.RefreshAsync(await _flow.RegisterAsync(), tokens.GetProperty("refresh_token").GetString()!);

        Assert.Equal("invalid_grant", await OAuthFlow.OAuthErrorAsync(appTokenAtOAuth, HttpStatusCode.BadRequest));
        await oauthTokenAtApp.AssertProblemAsync(HttpStatusCode.Unauthorized, "auth.refresh-invalid");
        Assert.Equal("invalid_grant", await OAuthFlow.OAuthErrorAsync(otherClient, HttpStatusCode.BadRequest));

        // None of that burnt the real token.
        Assert.Equal(HttpStatusCode.OK, (await _flow.RefreshAsync(clientId, tokens.GetProperty("refresh_token").GetString()!)).StatusCode);
    }

    // ---- confidential clients -----------------------------------------------

    [Fact]
    public async Task A_confidential_client_must_present_its_secret()
    {
        var user = await CreateAsync(_flow.Api);
        var registered = await (await _flow.RegisterRawAsync(new { redirect_uris = new[] { OAuthFlow.Redirect }, token_endpoint_auth_method = "client_secret_basic" })).JsonAsync();
        var clientId = registered.GetProperty("client_id").GetString()!;
        var secret = registered.GetProperty("client_secret").GetString()!;
        var (verifier, challenge) = OAuthFlow.NewPkce();

        var withoutSecret = await _flow.ExchangeAsync(clientId, await _flow.CodeAsync(user, clientId, challenge), verifier);
        Assert.Equal("invalid_client", await OAuthFlow.OAuthErrorAsync(withoutSecret, HttpStatusCode.Unauthorized));

        var code = await _flow.CodeAsync(user, clientId, challenge);
        var request = new HttpRequestMessage(HttpMethod.Post, "/oauth/token")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code", ["code"] = code, ["redirect_uri"] = OAuthFlow.Redirect, ["code_verifier"] = verifier,
            }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{clientId}:{secret}")));
        Assert.Equal(HttpStatusCode.OK, (await _flow.Anonymous().SendAsync(request, Ct)).StatusCode);
    }
}
