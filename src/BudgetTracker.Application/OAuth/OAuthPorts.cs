namespace BudgetTracker.Application.OAuth;

/// <summary>
/// Where this API's OAuth 2.1 authorization server lives (from configuration). The MCP endpoint is the only
/// protected resource; its URL is also the audience of the access tokens issued for it.
/// </summary>
public interface IOAuthServer
{
    /// <summary>The issuer: the API's public base URL, without a trailing slash.</summary>
    string Issuer { get; }

    /// <summary>The MCP resource (<c>{Issuer}/mcp</c>), the <c>aud</c> of OAuth access tokens.</summary>
    string McpResource { get; }

    /// <summary>The frontend page where the user signs in and approves a client.</summary>
    string ConsentPageUrl { get; }
}

/// <summary>A registered OAuth client. Public clients (PKCE only) have no secret.</summary>
public sealed record OAuthClientInfo(string ClientId, string? ClientName, IReadOnlyList<string> RedirectUris, string? SecretHash);

/// <summary>Dynamically registered clients (RFC 7591).</summary>
public interface IOAuthClientStore
{
    Task<OAuthClientInfo?> FindAsync(string clientId, CancellationToken cancellationToken);

    /// <summary>Adds the client to the unit of work (saved when the command succeeds).</summary>
    void Add(OAuthClientInfo client, DateTimeOffset createdAt);
}

/// <summary>What an authorization code stands for: who approved which client, for which redirect and PKCE challenge.</summary>
public sealed record AuthorizationGrant(Guid UserId, string ClientId, string RedirectUri, string CodeChallenge, string Resource);

/// <summary>Authorization codes: single use, short-lived, stored only as a hash. In memory, like the exchange codes.</summary>
public interface IAuthorizationCodeStore
{
    TimeSpan Lifetime { get; }

    string Issue(AuthorizationGrant grant);

    /// <summary>The grant behind the code, or null if it is unknown, used or expired. A code redeems once.</summary>
    AuthorizationGrant? Redeem(string code);
}
