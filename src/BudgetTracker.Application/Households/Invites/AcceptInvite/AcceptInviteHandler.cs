using BudgetTracker.Application.Abstractions;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Households.Invites.AcceptInvite;

internal sealed class AcceptInviteHandler(IHouseholdRepository households, ICurrentUser user, TimeProvider clock)
    : ICommandHandler<AcceptInviteCommand, Result<AcceptedInviteResponse>>
{
    public async ValueTask<Result<AcceptedInviteResponse>> Handle(AcceptInviteCommand command, CancellationToken cancellationToken)
    {
        var household = await households.GetByInviteTokenHashAsync(SecureTokens.Hash(command.Token), cancellationToken);
        if (household is null)
        {
            return HouseholdErrors.InviteInvalidOrExpired;
        }

        var accepted = household.AcceptInvite(SecureTokens.Hash(command.Token), user.Id, clock.GetUtcNow());
        return accepted.IsFailure ? accepted.Error : new AcceptedInviteResponse(household.Id);
    }
}
