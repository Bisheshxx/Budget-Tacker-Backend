using BudgetTracker.Domain.SharedKernel;

namespace BudgetTracker.Application.OAuth;

/// <summary>
/// OAuth failures. The <c>/oauth/*</c> endpoints answer them in the RFC 6749 format (<c>{ error, error_description }</c>,
/// the API maps each code to its RFC name); the consent endpoints under <c>/v1</c> answer problem+json as usual.
/// <see cref="InvalidClient"/> and <see cref="InvalidRedirectUri"/> are never redirected to the client: an unverified
/// redirect URI must not receive anything.
/// </summary>
public static class OAuthErrors
{
    public static Error InvalidRequest(string detail) => Error.Malformed("oauth.invalid-request", detail);

    public static Error InvalidClient { get; } =
        Error.Malformed("oauth.invalid-client", "Unknown client, or its credentials are wrong.");

    public static Error InvalidRedirectUri { get; } =
        Error.Malformed("oauth.invalid-redirect-uri", "That redirect URI is not registered for this client.");

    public static Error UnsupportedResponseType { get; } =
        Error.Malformed("oauth.unsupported-response-type", "Only the authorization code flow (response_type=code) is supported.");

    public static Error InvalidTarget { get; } =
        Error.Malformed("oauth.invalid-target", "Tokens can only be issued for this server's MCP endpoint.");

    public static Error InvalidGrant { get; } =
        Error.Malformed("oauth.invalid-grant", "The authorization code or refresh token is invalid, expired or already used.");

    public static Error UnsupportedGrantType { get; } =
        Error.Malformed("oauth.unsupported-grant-type", "Only authorization_code and refresh_token grants are supported.");

    public static Error InvalidClientMetadata(string detail) => Error.Malformed("oauth.invalid-client-metadata", detail);

    public static Error InvalidRedirectUriMetadata(string detail) => Error.Malformed("oauth.invalid-redirect-uri", detail);

    /// <summary>True when the error may be sent back to the client's redirect URI (the client and URI were verified).</summary>
    public static bool IsRedirectable(Error error) =>
        error.Code is not ("oauth.invalid-client" or "oauth.invalid-redirect-uri" or "validation.failed");
}
