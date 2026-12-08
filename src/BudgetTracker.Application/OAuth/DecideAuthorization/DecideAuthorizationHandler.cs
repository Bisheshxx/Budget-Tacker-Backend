using BudgetTracker.Application.Abstractions;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.OAuth.DecideAuthorization;

internal sealed class DecideAuthorizationHandler(IOAuthClientStore clients, IOAuthServer server, IAuthorizationCodeStore codes, ICurrentUser user)
    : ICommandHandler<DecideAuthorizationCommand, Result<AuthorizationRedirect>>
{
    public async ValueTask<Result<AuthorizationRedirect>> Handle(DecideAuthorizationCommand command, CancellationToken cancellationToken)
    {
        var validated = await AuthorizationRequests.ValidateAsync(command.Request, clients, server, cancellationToken);
        if (validated.IsFailure)
        {
            return validated.Error;
        }

        var v = validated.Value;
        if (!command.Approve)
        {
            return new AuthorizationRedirect(AuthorizationResponses.Failure(v.RedirectUri, "access_denied", "The user declined.", v.State, server.Issuer));
        }

        var code = codes.Issue(new AuthorizationGrant(user.Id, v.Client.ClientId, v.RedirectUri, v.CodeChallenge, v.Resource));
        return new AuthorizationRedirect(AuthorizationResponses.Success(v.RedirectUri, code, v.State, server.Issuer));
    }
}
