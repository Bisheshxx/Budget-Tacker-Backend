using BudgetTracker.Application.Auth;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.OAuth.RefreshAccessToken;

internal sealed class RefreshAccessTokenHandler(IOAuthClientStore clients, ITokenService tokens)
    : ICommandHandler<RefreshAccessTokenCommand, Result<AuthTokensResponse>>
{
    public async ValueTask<Result<AuthTokensResponse>> Handle(RefreshAccessTokenCommand command, CancellationToken cancellationToken)
    {
        var client = await ClientAuthentication.AuthenticateAsync(clients, command.ClientId, command.ClientSecret, cancellationToken);
        if (client.IsFailure)
        {
            return client.Error;
        }

        if (string.IsNullOrEmpty(command.RefreshToken) || command.RefreshToken.Length > 200)
        {
            return OAuthErrors.InvalidRequest("refresh_token is required.");
        }

        var refreshed = await tokens.RefreshAsync(command.RefreshToken, client.Value.ClientId, cancellationToken);
        return refreshed.IsFailure ? OAuthErrors.InvalidGrant : refreshed.Value;
    }
}
