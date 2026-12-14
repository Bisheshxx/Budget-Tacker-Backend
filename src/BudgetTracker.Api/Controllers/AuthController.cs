using BudgetTracker.Api.Http;
using BudgetTracker.Application.Auth;
using BudgetTracker.Application.Auth.ConfirmEmail;
using BudgetTracker.Application.Auth.ExchangeCode;
using BudgetTracker.Application.Auth.ForgotPassword;
using BudgetTracker.Application.Auth.GetSession;
using BudgetTracker.Application.Auth.Login;
using BudgetTracker.Application.Auth.Logout;
using BudgetTracker.Application.Auth.Refresh;
using BudgetTracker.Application.Auth.Register;
using BudgetTracker.Application.Auth.ResendConfirmation;
using BudgetTracker.Application.Auth.ResetPassword;
using Mediator;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace BudgetTracker.Api.Controllers;

/// <summary>
/// <c>IAuthRepository</c>. Tokens travel only in JSON bodies and the Authorization header; no auth cookie is ever set.
/// Google sign-in: <c>google/start</c> here, the callback is handled by the Google handler (<see cref="GoogleSignIn"/>),
/// and <c>exchange</c> trades its one-time code for tokens.
/// </summary>
[Route(ApiRoutes.V1 + "/auth")]
[EnableRateLimiting(RateLimitPolicies.Auth)]
public sealed class AuthController(ISender sender) : ApiControllerBase(sender)
{
    public sealed record RegisterRequest(string Email, string Password, string? TimeZone);

    public sealed record CredentialsRequest(string Email, string Password);

    public sealed record EmailRequest(string Email);

    public sealed record RefreshTokenRequest(string RefreshToken);

    public sealed record ConfirmEmailRequest(Guid UserId, string Token);

    public sealed record ResetPasswordRequest(Guid UserId, string Token, string NewPassword);

    public sealed record ExchangeRequest(string Code);

    /// <summary>Sign up. Returns 202: the account must confirm its email before it can sign in.</summary>
    [HttpPost("register")]
    [AllowAnonymous]
    [ProducesResponseType<RegisterResponse>(StatusCodes.Status202Accepted)]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken ct) =>
        FromResult(await Sender.Send(new RegisterCommand(request.Email, request.Password, request.TimeZone), ct), value => Accepted(value));

    /// <summary>From the emailed link. Signs the user in (single use).</summary>
    [HttpPost("confirm-email")]
    [AllowAnonymous]
    [ProducesResponseType<AuthTokensResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ConfirmEmail(ConfirmEmailRequest request, CancellationToken ct) =>
        FromResult(await Sender.Send(new ConfirmEmailCommand(request.UserId, request.Token), ct));

    /// <summary>Always 204, whether or not the account exists.</summary>
    [HttpPost("resend-confirmation")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ResendConfirmation(EmailRequest request, CancellationToken ct) =>
        FromResult(await Sender.Send(new ResendConfirmationCommand(request.Email), ct));

    [HttpPost("login")]
    [AllowAnonymous]
    [ProducesResponseType<AuthTokensResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Login(CredentialsRequest request, CancellationToken ct) =>
        FromResult(await Sender.Send(new LoginCommand(request.Email, request.Password), ct));

    /// <summary>Consumes the refresh token and returns a new pair. A reused token ends the whole session family.</summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [ProducesResponseType<AuthTokensResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Refresh(RefreshTokenRequest request, CancellationToken ct) =>
        FromResult(await Sender.Send(new RefreshCommand(request.RefreshToken), ct));

    /// <summary>Always 204, even for an unknown token, so it is safe to retry.</summary>
    [HttpPost("logout")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(RefreshTokenRequest request, CancellationToken ct) =>
        FromResult(await Sender.Send(new LogoutCommand(request.RefreshToken), ct));

    [HttpGet("session")]
    [ProducesResponseType<SessionResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Session(CancellationToken ct) =>
        FromResult(await Sender.Send(new GetSessionQuery(), ct));

    /// <summary>Always 204, whether or not the account exists.</summary>
    [HttpPost("forgot-password")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ForgotPassword(EmailRequest request, CancellationToken ct) =>
        FromResult(await Sender.Send(new ForgotPasswordCommand(request.Email), ct));

    /// <summary>From the emailed link. Signs out every session.</summary>
    [HttpPost("reset-password")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest request, CancellationToken ct) =>
        FromResult(await Sender.Send(new ResetPasswordCommand(request.UserId, request.Token, request.NewPassword), ct));

    /// <summary>
    /// Browser navigation (not fetch): redirects to Google. Afterwards the browser lands on <paramref name="redirectTo"/>
    /// with <c>?code=</c> (trade it at <c>exchange</c>) or <c>?error=auth.external-login-failed</c>.
    /// <paramref name="timeZone"/> is the browser's IANA zone, used only when this sign-in creates the account.
    /// </summary>
    [HttpGet("google/start")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status302Found)]
    public async Task<IActionResult> GoogleStart(
        [FromQuery] string? redirectTo,
        [FromQuery] string? timeZone,
        [FromServices] RedirectAllowList allowList,
        [FromServices] IAuthenticationSchemeProvider schemes)
    {
        if (await schemes.GetSchemeAsync(GoogleSignIn.Scheme) is null)
        {
            return ProblemFor(AuthErrors.ProviderNotConfigured);
        }

        if (!allowList.IsAllowed(redirectTo))
        {
            return ProblemFor(AuthErrors.RedirectNotAllowed);
        }

        var properties = new AuthenticationProperties();
        properties.Items[GoogleSignIn.RedirectItem] = redirectTo;
        if (!string.IsNullOrWhiteSpace(timeZone) && timeZone.Length <= 64)
        {
            properties.Items[GoogleSignIn.TimeZoneItem] = timeZone;
        }

        return Challenge(properties, GoogleSignIn.Scheme);
    }

    /// <summary>Trades the one-time code from the Google redirect for tokens. Single use, valid 60 seconds.</summary>
    [HttpPost("exchange")]
    [AllowAnonymous]
    [ProducesResponseType<AuthTokensResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Exchange(ExchangeRequest request, CancellationToken ct) =>
        FromResult(await Sender.Send(new ExchangeCodeCommand(request.Code), ct));
}
