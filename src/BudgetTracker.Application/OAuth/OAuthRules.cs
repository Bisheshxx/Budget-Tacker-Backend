using System.Net;
using System.Security.Cryptography;
using System.Text;
using BudgetTracker.Application.Abstractions;

namespace BudgetTracker.Application.OAuth;

/// <summary>The pure protocol rules: redirect URIs (RFC 8252 loopback), PKCE S256 (RFC 7636) and the resource (RFC 8707).</summary>
public static class OAuthRules
{
    public const string ChallengeMethod = "S256";

    /// <summary>
    /// A redirect URI a client may register: absolute, no fragment, and either https or http on a loopback address
    /// (native apps and CLIs such as Claude Code listen on localhost).
    /// </summary>
    public static bool IsAllowedRedirectUri(string value) =>
        value.Length <= 2000
        && Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && string.IsNullOrEmpty(uri.Fragment)
        && string.IsNullOrEmpty(uri.UserInfo)
        && (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && IsLoopback(uri)));

    /// <summary>
    /// Exact string match, except that for an http loopback URI the port may differ (RFC 8252 section 7.3: the
    /// client picks a free port at request time).
    /// </summary>
    public static bool RedirectMatches(string registered, string requested)
    {
        if (string.Equals(registered, requested, StringComparison.Ordinal))
        {
            return true;
        }

        return Uri.TryCreate(registered, UriKind.Absolute, out var a)
            && Uri.TryCreate(requested, UriKind.Absolute, out var b)
            && a.Scheme == Uri.UriSchemeHttp && b.Scheme == Uri.UriSchemeHttp
            && IsLoopback(a) && IsLoopback(b)
            && string.Equals(a.Host, b.Host, StringComparison.OrdinalIgnoreCase)
            && string.Equals(a.PathAndQuery, b.PathAndQuery, StringComparison.Ordinal)
            && string.IsNullOrEmpty(b.Fragment);
    }

    /// <summary>A code challenge: the base64url SHA-256 of a verifier, so exactly 43 base64url characters.</summary>
    public static bool IsValidChallenge(string? challenge) =>
        challenge is { Length: 43 } && challenge.All(IsBase64UrlChar);

    /// <summary>True when <paramref name="verifier"/> (43..128 unreserved characters) hashes to <paramref name="challenge"/>.</summary>
    public static bool VerifierMatches(string? verifier, string challenge)
    {
        if (verifier is null || verifier.Length is < 43 or > 128 || !verifier.All(IsUnreserved))
        {
            return false;
        }

        var computed = SecureTokens.Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(computed), Encoding.ASCII.GetBytes(challenge));
    }

    /// <summary>
    /// The resource a token is for. Absent means the MCP endpoint (the only resource); otherwise it must name it,
    /// ignoring a trailing slash. Null when it names something else.
    /// </summary>
    public static string? ResolveResource(string? requested, string mcpResource) =>
        string.IsNullOrEmpty(requested) || string.Equals(requested.TrimEnd('/'), mcpResource, StringComparison.Ordinal)
            ? mcpResource
            : null;

    private static bool IsLoopback(Uri uri) =>
        uri.IsLoopback || (IPAddress.TryParse(uri.Host.Trim('[', ']'), out var ip) && IPAddress.IsLoopback(ip));

    private static bool IsBase64UrlChar(char c) => char.IsAsciiLetterOrDigit(c) || c is '-' or '_';

    private static bool IsUnreserved(char c) => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' or '~';
}
