using BudgetTracker.Application.Abstractions;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Auth.GetSession;

internal sealed class GetSessionHandler(IIdentityService identity, ICurrentUser user)
    : IQueryHandler<GetSessionQuery, Result<SessionResponse>>
{
    public async ValueTask<Result<SessionResponse>> Handle(GetSessionQuery query, CancellationToken cancellationToken)
    {
        var found = await identity.FindAsync(user.Id, cancellationToken);
        return found is null
            ? Error.Unauthenticated("auth.unauthenticated", "Please sign in.")
            : new SessionResponse(found);
    }
}
