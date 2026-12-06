using BudgetTracker.Application.Abstractions;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Households.Invites.CreateInvite;

internal sealed class CreateInviteHandler(IHouseholdRepository households, ICurrentUser user, TimeProvider clock)
    : ICommandHandler<CreateInviteCommand, Result<CreatedInviteResponse>>
{
    public async ValueTask<Result<CreatedInviteResponse>> Handle(CreateInviteCommand command, CancellationToken cancellationToken)
    {
        var household = await households.GetAsync(command.HouseholdId, cancellationToken);
        if (household is null)
        {
            return HouseholdErrors.NotAMember;
        }

        var token = SecureTokens.New();
        var invite = household.CreateInvite(user.Id, SecureTokens.Hash(token), clock.GetUtcNow());
        return invite.IsFailure
            ? invite.Error
            : new CreatedInviteResponse(invite.Value.Id, token, invite.Value.ExpiresAt);
    }
}
