namespace BudgetTracker.Application.OAuth;

/// <summary>Builds the redirect back to the client (RFC 6749 section 4.1.2, plus <c>iss</c> from RFC 9207).</summary>
public static class AuthorizationResponses
{
    public static string Success(string redirectUri, string code, string? state, string issuer) =>
        Append(redirectUri, [("code", code), ("state", state), ("iss", issuer)]);

    public static string Failure(string redirectUri, string error, string? description, string? state, string issuer) =>
        Append(redirectUri, [("error", error), ("error_description", description), ("state", state), ("iss", issuer)]);

    private static string Append(string redirectUri, (string Name, string? Value)[] parameters)
    {
        var query = string.Join('&', parameters
            .Where(p => p.Value is not null)
            .Select(p => $"{p.Name}={Uri.EscapeDataString(p.Value!)}"));
        return redirectUri + (redirectUri.Contains('?', StringComparison.Ordinal) ? "&" : "?") + query;
    }
}
