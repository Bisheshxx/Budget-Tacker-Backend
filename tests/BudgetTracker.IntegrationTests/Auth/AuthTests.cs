using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using BudgetTracker.Infrastructure.Identity;
using BudgetTracker.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;
using static BudgetTracker.IntegrationTests.Infrastructure.TestUsers;

namespace BudgetTracker.IntegrationTests.Auth;

public class AuthTests(TestHost host)
{
    private readonly ApiFactory _api = host.Factory;
    private readonly HttpClient _anon = host.Factory.CreateClient();

    private Task<HttpResponseMessage> Post(string path, object body) => _anon.PostAsJsonAsync(path, body, Ct);

    // ---- register ------------------------------------------------------------

    [Fact]
    public async Task Register_returns_202_and_emails_a_confirmation_link()
    {
        var email = NewEmail();
        var response = await Post("/v1/auth/register", new { email, password = Password });

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.True((await response.JsonAsync()).GetProperty("confirmationRequired").GetBoolean());
        Assert.Single(_api.Emails.To(email));
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task Register_with_a_taken_email_is_409()
    {
        var email = NewEmail();
        await Post("/v1/auth/register", new { email, password = Password });

        var again = await Post("/v1/auth/register", new { email, password = Password });

        await again.AssertProblemAsync(HttpStatusCode.Conflict, "auth.email-taken");
    }

    [Fact]
    public async Task Register_with_a_weak_password_is_422() =>
        await (await Post("/v1/auth/register", new { email = NewEmail(), password = "short" }))
            .AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "auth.weak-password");

    [Fact]
    public async Task Register_with_an_invalid_email_is_422() =>
        await (await Post("/v1/auth/register", new { email = "not-an-email", password = Password }))
            .AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "auth.invalid-email");

    [Fact]
    public async Task Register_creates_profile_and_personal_household_in_the_given_zone()
    {
        var user = await CreateAsync(_api);

        var households = await user.Client.GetFromJsonAsync<System.Text.Json.JsonElement>("/v1/households", Ct);
        var personal = Assert.Single(households.EnumerateArray());
        Assert.True(personal.GetProperty("isPersonal").GetBoolean());
        Assert.Equal("admin", personal.GetProperty("role").GetString());
        Assert.Equal("Pacific/Auckland", personal.GetProperty("timeZone").GetString());

        var profile = await user.Client.GetFromJsonAsync<System.Text.Json.JsonElement>("/v1/profile", Ct);
        Assert.Equal(user.Id, profile.GetProperty("id").GetGuid());
        Assert.Equal(user.Id, profile.GetProperty("authUserId").GetGuid());
        Assert.Equal(user.Email, profile.GetProperty("email").GetString());
    }

    // ---- login and email confirmation ------------------------------------------

    [Fact]
    public async Task Login_before_confirming_is_403_but_only_with_the_right_password()
    {
        var email = NewEmail();
        await Post("/v1/auth/register", new { email, password = Password });

        await (await Post("/v1/auth/login", new { email, password = "wrong password" }))
            .AssertProblemAsync(HttpStatusCode.Unauthorized, "auth.invalid-credentials");
        await (await Post("/v1/auth/login", new { email, password = Password }))
            .AssertProblemAsync(HttpStatusCode.Forbidden, "auth.email-unconfirmed");
    }

    [Fact]
    public async Task Login_with_unknown_email_is_401() =>
        await (await Post("/v1/auth/login", new { email = NewEmail(), password = Password }))
            .AssertProblemAsync(HttpStatusCode.Unauthorized, "auth.invalid-credentials");

    [Fact]
    public async Task Login_returns_tokens_and_the_access_token_works()
    {
        var user = await CreateAsync(_api);

        var login = await Post("/v1/auth/login", new { email = user.Email, password = Password });

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var body = await login.JsonAsync();
        Assert.Equal(900, body.GetProperty("expiresIn").GetInt32());
        Assert.Equal(user.Id, body.GetProperty("user").GetProperty("id").GetGuid());

        var client = _api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body.GetProperty("accessToken").GetString());
        var session = await client.GetFromJsonAsync<System.Text.Json.JsonElement>("/v1/auth/session", Ct);
        Assert.Equal(user.Email, session.GetProperty("user").GetProperty("email").GetString());
    }

    [Fact]
    public async Task Five_wrong_passwords_lock_the_account_with_retry_after()
    {
        var user = await CreateAsync(_api);
        for (var i = 0; i < 4; i++)
        {
            await Post("/v1/auth/login", new { email = user.Email, password = "wrong password" });
        }

        var fifth = await Post("/v1/auth/login", new { email = user.Email, password = "wrong password" });
        await fifth.AssertProblemAsync(HttpStatusCode.TooManyRequests, "auth.locked-out");
        Assert.True(fifth.Headers.RetryAfter is not null);

        // Even the right password is refused while locked out.
        await (await Post("/v1/auth/login", new { email = user.Email, password = Password }))
            .AssertProblemAsync(HttpStatusCode.TooManyRequests, "auth.locked-out");
    }

    [Fact]
    public async Task A_confirmation_link_works_once()
    {
        var email = NewEmail();
        await Post("/v1/auth/register", new { email, password = Password });
        var (userId, token) = ConfirmationLink(_api, email);

        Assert.Equal(HttpStatusCode.OK, (await Post("/v1/auth/confirm-email", new { userId, token })).StatusCode);
        await (await Post("/v1/auth/confirm-email", new { userId, token }))
            .AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "auth.confirmation-token-invalid");
    }

    [Fact]
    public async Task A_tampered_confirmation_token_is_422()
    {
        var email = NewEmail();
        await Post("/v1/auth/register", new { email, password = Password });
        var (userId, _) = ConfirmationLink(_api, email);

        await (await Post("/v1/auth/confirm-email", new { userId, token = "bm90LWEtdG9rZW4" }))
            .AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "auth.confirmation-token-invalid");
    }

    [Fact]
    public async Task Resend_is_always_204_and_only_mails_unconfirmed_accounts()
    {
        var email = NewEmail();
        await Post("/v1/auth/register", new { email, password = Password });

        Assert.Equal(HttpStatusCode.NoContent, (await Post("/v1/auth/resend-confirmation", new { email })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Post("/v1/auth/resend-confirmation", new { email = NewEmail() })).StatusCode);
        Assert.Equal(2, _api.Emails.To(email).Count);
    }

    // ---- refresh rotation and reuse detection ----------------------------------

    [Fact]
    public async Task Refresh_rotates_the_token()
    {
        var user = await CreateAsync(_api);

        var first = await Post("/v1/auth/refresh", new { refreshToken = user.RefreshToken });
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var next = (await first.JsonAsync()).GetProperty("refreshToken").GetString();
        Assert.NotEqual(user.RefreshToken, next);

        Assert.Equal(HttpStatusCode.OK, (await Post("/v1/auth/refresh", new { refreshToken = next })).StatusCode);
    }

    [Fact]
    public async Task Reusing_a_refresh_token_revokes_the_whole_family()
    {
        var user = await CreateAsync(_api);
        var rotated = (await (await Post("/v1/auth/refresh", new { refreshToken = user.RefreshToken })).JsonAsync())
            .GetProperty("refreshToken").GetString();

        // The old token comes back: it leaked.
        await (await Post("/v1/auth/refresh", new { refreshToken = user.RefreshToken }))
            .AssertProblemAsync(HttpStatusCode.Unauthorized, "auth.refresh-reuse-detected");

        // And the legitimate newer token is dead too.
        await (await Post("/v1/auth/refresh", new { refreshToken = rotated }))
            .AssertProblemAsync(HttpStatusCode.Unauthorized, "auth.refresh-reuse-detected");
    }

    [Fact]
    public async Task Unknown_refresh_token_is_401() =>
        await (await Post("/v1/auth/refresh", new { refreshToken = "nope" }))
            .AssertProblemAsync(HttpStatusCode.Unauthorized, "auth.refresh-invalid");

    [Fact]
    public async Task Refresh_after_the_absolute_cap_is_401()
    {
        var factory = host.CreateFactory(new Dictionary<string, string> { ["Jwt:RefreshTokenDays"] = "1" });
        await using var _ = factory;
        var user = await CreateAsync(factory);

        factory.Clock.Advance(TimeSpan.FromDays(2));

        var response = await factory.CreateClient().PostAsJsonAsync("/v1/auth/refresh", new { refreshToken = user.RefreshToken }, Ct);
        await response.AssertProblemAsync(HttpStatusCode.Unauthorized, "auth.refresh-invalid");
    }

    [Fact]
    public async Task Logout_revokes_and_is_always_204()
    {
        var user = await CreateAsync(_api);

        Assert.Equal(HttpStatusCode.NoContent, (await Post("/v1/auth/logout", new { refreshToken = user.RefreshToken })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Post("/v1/auth/logout", new { refreshToken = "unknown" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post("/v1/auth/refresh", new { refreshToken = user.RefreshToken })).StatusCode);
    }

    // ---- tokens --------------------------------------------------------------

    [Fact]
    public async Task No_token_is_401_with_problem_json() =>
        await (await _anon.GetAsync("/v1/profile", Ct)).AssertProblemAsync(HttpStatusCode.Unauthorized, "auth.unauthenticated");

    [Fact]
    public async Task An_expired_access_token_is_401()
    {
        var factory = host.CreateFactory(new Dictionary<string, string>());
        await using var _ = factory;
        var user = await CreateAsync(factory);

        factory.Clock.Advance(TimeSpan.FromMinutes(16));

        Assert.Equal(HttpStatusCode.Unauthorized, (await user.Client.GetAsync("/v1/profile", Ct)).StatusCode);
    }

    [Fact]
    public async Task A_token_signed_with_another_key_is_401()
    {
        var client = _api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiIwMTk1YzBkZS0wMDAwLTcwMDAtODAwMC0wMDAwMDAwMDAwMDEifQ.c2lnbmF0dXJl");

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/v1/profile", Ct)).StatusCode);
    }

    // ---- password reset --------------------------------------------------------

    [Fact]
    public async Task Forgot_password_is_always_204()
    {
        Assert.Equal(HttpStatusCode.NoContent, (await Post("/v1/auth/forgot-password", new { email = NewEmail() })).StatusCode);
    }

    [Fact]
    public async Task Reset_sets_the_password_and_signs_out_every_session()
    {
        var user = await CreateAsync(_api);
        Assert.Equal(HttpStatusCode.NoContent, (await Post("/v1/auth/forgot-password", new { email = user.Email })).StatusCode);
        var (userId, token) = ResetLink(_api, user.Email);

        var reset = await Post("/v1/auth/reset-password", new { userId, token, newPassword = "a brand new passphrase" });

        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post("/v1/auth/refresh", new { refreshToken = user.RefreshToken })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Post("/v1/auth/login", new { email = user.Email, password = "a brand new passphrase" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post("/v1/auth/login", new { email = user.Email, password = Password })).StatusCode);

        // Single use.
        await (await Post("/v1/auth/reset-password", new { userId, token, newPassword = "yet another passphrase" }))
            .AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "auth.reset-token-invalid");
    }

    [Fact]
    public async Task Reset_with_a_weak_password_is_422()
    {
        var user = await CreateAsync(_api);
        await Post("/v1/auth/forgot-password", new { email = user.Email });
        var (userId, token) = ResetLink(_api, user.Email);

        await (await Post("/v1/auth/reset-password", new { userId, token, newPassword = "short" }))
            .AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "auth.weak-password");
    }

    // Identity checks emailed-token expiry against the real clock (it ignores TimeProvider), so the lifetimes are
    // asserted from configuration rather than by moving a fake clock.
    [Fact]
    public void Reset_links_live_one_hour_and_confirmation_links_one_day()
    {
        var options = _api.Services.GetRequiredService<IOptionsMonitor<PasswordResetTokenProviderOptions>>().Get(PasswordResetTokenProvider.ProviderName);
        var defaults = _api.Services.GetRequiredService<IOptionsMonitor<DataProtectionTokenProviderOptions>>().Get(TokenOptions.DefaultProvider);

        Assert.Equal(TimeSpan.FromHours(1), options.TokenLifespan);
        Assert.Equal(TimeSpan.FromDays(1), defaults.TokenLifespan);
    }

    // ---- rate limits -------------------------------------------------------------

    [Fact]
    public async Task Auth_endpoints_are_rate_limited_with_retry_after()
    {
        var factory = host.CreateFactory(new Dictionary<string, string> { ["RateLimits:AuthPerMinute"] = "2" });
        await using var _ = factory;
        var client = factory.CreateClient();

        HttpResponseMessage last = null!;
        for (var i = 0; i < 3; i++)
        {
            last = await client.PostAsJsonAsync("/v1/auth/forgot-password", new { email = NewEmail() }, Ct);
        }

        await last.AssertProblemAsync(HttpStatusCode.TooManyRequests, "rate-limit.exceeded");
        Assert.NotNull(last.Headers.RetryAfter);
    }
}
