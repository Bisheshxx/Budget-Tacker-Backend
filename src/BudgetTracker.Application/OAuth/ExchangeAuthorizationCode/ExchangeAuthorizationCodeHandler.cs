using BudgetTracker.Application.Auth;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.OAuth.ExchangeAuthorizationCode;

internal sealed class ExchangeAuthorizationCodeHandler(
    IOAuthClientStore clients,
    IAuthorizationCodeStore codes,
    IIdentityService identity,
    ITokenService tokens) : ICommandHandler<ExchangeAuthorizationCodeCommand, Result<AuthTokensResponse>>
{
    public async ValueTask<Result<AuthTokensResponse>> Handle(ExchangeAuthorizationCodeCommand command, CancellationToken cancellationToken)
    {
        var client = await ClientAuthentication.AuthenticateAsync(clients, command.ClientId, command.ClientSecret, cancellationToken);
        if (client.IsFailure)
        {
            return client.Error;
        }

        if (string.IsNullOrEmpty(command.Code) || string.IsNullOrEmpty(command.RedirectUri) || string.IsNullOrEmpty(command.CodeVerifier))
        {
            return OAuthErrors.InvalidRequest("code, redirect_uri and code_verifier are required.");
        }

        // Redeeming consumes the code whatever happens next: a code presented wrongly is burnt.
        if (codes.Redeem(command.Code) is not { } grant
            || grant.ClientId != client.Value.ClientId
            || !string.Equals(grant.RedirectUri, command.RedirectUri, StringComparison.Ordinal)
            || !OAuthRules.VerifierMatches(command.CodeVerifier, grant.CodeChallenge))
        {
            return OAuthErrors.InvalidGrant;
        }

        if (!string.IsNullOrEmpty(command.Resource) && OAuthRules.ResolveResource(command.Resource, grant.Resource) is null)
        {
            return OAuthErrors.InvalidTarget;
        }

        var user = await identity.FindAsync(grant.UserId, cancellationToken);
        return user is null
            ? OAuthErrors.InvalidGrant
            : await tokens.IssueAsync(user, new TokenClient(grant.ClientId, grant.Resource), cancellationToken);
    }
}
