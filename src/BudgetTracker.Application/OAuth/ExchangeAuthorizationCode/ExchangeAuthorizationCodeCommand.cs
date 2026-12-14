using BudgetTracker.Application.Auth;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.OAuth.ExchangeAuthorizationCode;

/// <summary>
/// <c>grant_type=authorization_code</c>: trades a code for tokens. The code is single use and 60 seconds long; it must
/// come back from the client it was issued to, with the same redirect URI and the PKCE verifier for its challenge.
/// The access token's audience is the MCP resource, so it cannot call the REST API.
/// </summary>
public sealed record ExchangeAuthorizationCodeCommand(
    string? ClientId,
    string? ClientSecret,
    string? Code,
    string? RedirectUri,
    string? CodeVerifier,
    string? Resource) : ICommand<Result<AuthTokensResponse>>;
