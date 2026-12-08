namespace BudgetTracker.Application.OAuth;

/// <summary>The RFC 7591 registration response. <c>ClientSecret</c> is shown once, for confidential clients only.</summary>
public sealed record OAuthClientRegistration(
    string ClientId,
    string? ClientSecret,
    string? ClientName,
    IReadOnlyList<string> RedirectUris,
    string TokenEndpointAuthMethod,
    IReadOnlyList<string> GrantTypes,
    IReadOnlyList<string> ResponseTypes,
    long ClientIdIssuedAt);
