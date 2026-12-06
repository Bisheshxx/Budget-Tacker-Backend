using BudgetTracker.Application.Abstractions;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Households.Invites.RevokeInvite;

internal sealed class RevokeInviteHandler(IHouseholdRepository households, ICurrentUser user, TimeProvider clock)
    : ICommandHandler<RevokeInviteCommand, Result>
{
    public async ValueTask<Result> Handle(RevokeInviteCommand command, CancellationToken cancellationToken)
    {
        var household = await households.GetByInviteIdAsync(command.InviteId, cancellationToken);
        if (household?.ActiveMember(user.Id) is null)
        {
            return Result.Failure(HouseholdErrors.InviteNotFound);
        }

        return household.RevokeInvite(user.Id, command.InviteId, clock.GetUtcNow());
    }
}
