using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.OAuth.GetAuthorization;

internal sealed class GetAuthorizationHandler(IOAuthClientStore clients, IOAuthServer server)
    : IQueryHandler<GetAuthorizationQuery, Result<AuthorizationDetails>>
{
    public async ValueTask<Result<AuthorizationDetails>> Handle(GetAuthorizationQuery query, CancellationToken cancellationToken)
    {
        var validated = await AuthorizationRequests.ValidateAsync(query.Request, clients, server, cancellationToken);
        if (validated.IsFailure)
        {
            return validated.Error;
        }

        var v = validated.Value;
        return new AuthorizationDetails(v.Client.ClientId, v.Client.ClientName, v.RedirectUri, v.Resource);
    }
}
