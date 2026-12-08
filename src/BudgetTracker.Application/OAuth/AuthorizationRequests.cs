using BudgetTracker.Domain.SharedKernel;

namespace BudgetTracker.Application.OAuth;

/// <summary>
/// Validates an authorization request, in the order RFC 6749 section 4.1.2.1 needs: first the client and redirect
/// URI (failures there are never redirected), then everything else (those failures go back to the client).
/// Shared by <c>GET /oauth/authorize</c>, the consent page's lookup and the consent decision, so all three agree.
/// </summary>
internal static class AuthorizationRequests
{
    public static async Task<Result<ValidatedAuthorization>> ValidateAsync(
        AuthorizationRequest request, IOAuthClientStore clients, IOAuthServer server, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(request.ClientId) || request.ClientId.Length > 100
            || await clients.FindAsync(request.ClientId, cancellationToken) is not { } client)
        {
            return OAuthErrors.InvalidClient;
        }

        var redirect = request.RedirectUri;
        if (string.IsNullOrEmpty(redirect) || !client.RedirectUris.Any(registered => OAuthRules.RedirectMatches(registered, redirect)))
        {
            return OAuthErrors.InvalidRedirectUri;
        }

        if (request.ResponseType != "code")
        {
            return OAuthErrors.UnsupportedResponseType;
        }

        if (request.CodeChallengeMethod != OAuthRules.ChallengeMethod || !OAuthRules.IsValidChallenge(request.CodeChallenge))
        {
            return OAuthErrors.InvalidRequest("PKCE is required: send a code_challenge with code_challenge_method=S256.");
        }

        if (request.State is { Length: > 500 })
        {
            return OAuthErrors.InvalidRequest("state is too long.");
        }

        if (OAuthRules.ResolveResource(request.Resource, server.McpResource) is not { } resource)
        {
            return OAuthErrors.InvalidTarget;
        }

        return new ValidatedAuthorization(client, redirect, request.CodeChallenge!, resource, request.State);
    }
}
