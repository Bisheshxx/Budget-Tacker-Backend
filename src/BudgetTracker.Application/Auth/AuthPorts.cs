using BudgetTracker.Domain.SharedKernel;

namespace BudgetTracker.Application.Auth;

/// <summary>The user as the client sees it (<c>AuthSession.user</c>).</summary>
public sealed record AuthUserResponse(Guid Id, string? Email);

/// <summary>
/// Returned by login, refresh and email confirmation. The access token is a short-lived JWT; the refresh token is
/// opaque, single-use and rotates. Both travel in JSON bodies and the Authorization header only, never cookies.
/// </summary>
public sealed record AuthTokensResponse(string AccessToken, int ExpiresIn, string RefreshToken, AuthUserResponse User);

/// <summary>Accounts, passwords and emailed tokens (ASP.NET Core Identity lives behind this in Infrastructure).</summary>
public interface IIdentityService
{
    /// <summary>Creates an unconfirmed account. Fails with <c>auth.email-taken</c> or <c>auth.weak-password</c>.</summary>
    Task<Result<Guid>> CreateUserAsync(string email, string password, CancellationToken cancellationToken);

    /// <summary>
    /// Checks a password, counting failures towards lockout. Fails with <c>auth.invalid-credentials</c>,
    /// <c>auth.locked-out</c> (with Retry-After) or, only once the password is right, <c>auth.email-unconfirmed</c>.
    /// </summary>
    Task<Result<AuthUserResponse>> CheckPasswordAsync(string email, string password, CancellationToken cancellationToken);

    /// <summary>Confirms the email with the emailed token. Fails with <c>auth.confirmation-token-invalid</c>.</summary>
    Task<Result<AuthUserResponse>> ConfirmEmailAsync(Guid userId, string token, CancellationToken cancellationToken);

    /// <summary>Emails a confirmation link to an unconfirmed account; does nothing otherwise.</summary>
    Task SendConfirmationAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>The account for this email if it exists and is still unconfirmed.</summary>
    Task<Guid?> FindUnconfirmedAsync(string email, CancellationToken cancellationToken);

    /// <summary>Emails a reset link if the account exists and has a password; does nothing otherwise.</summary>
    Task SendPasswordResetAsync(string email, CancellationToken cancellationToken);

    /// <summary>Sets a new password from the emailed token. Fails with <c>auth.reset-token-invalid</c> or <c>auth.weak-password</c>.</summary>
    Task<Result> ResetPasswordAsync(Guid userId, string token, string newPassword, CancellationToken cancellationToken);

    Task<AuthUserResponse?> FindAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Finds or creates the account behind an external sign-in (Google). A known login signs in. Otherwise the
    /// provider must vouch for the email: an existing account with that email is linked only if its email is
    /// confirmed (so nobody can pre-register someone's address and wait), and a new account starts confirmed and
    /// without a password. Fails with <c>auth.external-login-failed</c>.
    /// </summary>
    Task<Result<ExternalAccount>> SignInExternalAsync(ExternalLogin login, CancellationToken cancellationToken);
}

/// <summary>What the provider told us. <c>ProviderKey</c> is its stable user id (Google's <c>sub</c>), never the email.</summary>
public sealed record ExternalLogin(string Provider, string ProviderKey, string? Email, bool EmailVerified);

/// <summary><c>Created</c> is true when this sign-in made the account (it still needs a profile and a Personal household).</summary>
public sealed record ExternalAccount(Guid UserId, string Email, bool Created);

/// <summary>
/// One-time codes that finish an external sign-in: the callback redirects to the frontend with one, and the
/// frontend trades it for tokens with <c>POST /v1/auth/exchange</c>. Single use, short-lived, stored only as a hash.
/// </summary>
public interface IExchangeCodeStore
{
    TimeSpan Lifetime { get; }

    string Issue(Guid userId);

    /// <summary>The user the code was issued for, or null if it is unknown, used or expired. A code redeems once.</summary>
    Guid? Redeem(string code);
}

/// <summary>
/// The OAuth client a token family belongs to and the audience its access tokens carry (the MCP resource).
/// Null for the app's own sign-ins, whose tokens carry the API audience.
/// </summary>
public sealed record TokenClient(string ClientId, string Audience);

/// <summary>Access JWTs and rotating refresh tokens with reuse detection.</summary>
public interface ITokenService
{
    /// <summary>Starts a new refresh-token family (a new sign-in to the app).</summary>
    Task<AuthTokensResponse> IssueAsync(AuthUserResponse user, CancellationToken cancellationToken) =>
        IssueAsync(user, client: null, cancellationToken);

    /// <summary>Starts a new refresh-token family, for an OAuth client when <paramref name="client"/> is set.</summary>
    Task<AuthTokensResponse> IssueAsync(AuthUserResponse user, TokenClient? client, CancellationToken cancellationToken);

    /// <summary>Refreshes a token of the app's own sign-ins (never an OAuth client's).</summary>
    Task<Result<AuthTokensResponse>> RefreshAsync(string refreshToken, CancellationToken cancellationToken) =>
        RefreshAsync(refreshToken, clientId: null, cancellationToken);

    /// <summary>
    /// Consumes a refresh token and returns a new pair with the same client and audience. The token must belong to
    /// <paramref name="clientId"/> (null: the app's own sign-ins), otherwise <c>auth.refresh-invalid</c>. A token
    /// presented twice means it leaked: the whole family is revoked (persisted even though this call fails) and the
    /// result is <c>auth.refresh-reuse-detected</c>.
    /// </summary>
    Task<Result<AuthTokensResponse>> RefreshAsync(string refreshToken, string? clientId, CancellationToken cancellationToken);

    /// <summary>Revokes the token's family. Unknown tokens are ignored.</summary>
    Task RevokeFamilyAsync(string refreshToken, CancellationToken cancellationToken);

    /// <summary>Revokes every refresh token the user holds (after a password reset).</summary>
    Task RevokeAllAsync(Guid userId, CancellationToken cancellationToken);
}

public static class AuthErrors
{
    public static Error EmailTaken { get; } =
        Error.Conflict("auth.email-taken", "An account with that email already exists.");

    public static Error InvalidCredentials { get; } =
        Error.Unauthenticated("auth.invalid-credentials", "That email and password don't match.");

    public static Error EmailUnconfirmed { get; } =
        Error.Forbidden("auth.email-unconfirmed", "Please confirm your email first. We can send the link again.");

    public static Error RefreshInvalid { get; } =
        Error.Unauthenticated("auth.refresh-invalid", "Your session has ended. Please sign in again.");

    public static Error RefreshReuseDetected { get; } =
        Error.Unauthenticated("auth.refresh-reuse-detected", "Your session has ended for your safety. Please sign in again.");

    public static Error ConfirmationTokenInvalid { get; } =
        Error.Validation("auth.confirmation-token-invalid", "This confirmation link is invalid or has expired.");

    public static Error ResetTokenInvalid { get; } =
        Error.Validation("auth.reset-token-invalid", "This reset link is invalid or has expired.");

    public static Error ExternalLoginFailed { get; } =
        Error.Unauthenticated("auth.external-login-failed", "We couldn't sign you in with that account.");

    public static Error ExchangeCodeInvalid { get; } =
        Error.Unauthenticated("auth.exchange-code-invalid", "That sign-in link has expired. Please try again.");

    public static Error RedirectNotAllowed { get; } =
        Error.Malformed("auth.redirect-not-allowed", "That redirect address is not allowed.");

    public static Error ProviderNotConfigured { get; } =
        Error.NotFound("auth.provider-not-configured", "Signing in with that provider is not available.");

    public static Error LockedOut(int retryAfterSeconds) =>
        Error.RateLimited("auth.locked-out", "Too many attempts. Please wait a few minutes and try again.") with
        {
            RetryAfterSeconds = retryAfterSeconds,
        };

    public static Error WeakPassword(IReadOnlyList<string> reasons) =>
        Error.Validation("auth.weak-password", reasons.Count > 0 ? reasons[0] : "Choose a stronger password.", new Dictionary<string, string[]>
        {
            ["password"] = [.. reasons],
        });
}
