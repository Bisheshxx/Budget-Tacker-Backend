using BudgetTracker.Application.Abstractions;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Households.RemoveMember;

internal sealed class RemoveMemberHandler(IHouseholdRepository households, ICurrentUser user, TimeProvider clock)
    : ICommandHandler<RemoveMemberCommand, Result>
{
    public async ValueTask<Result> Handle(RemoveMemberCommand command, CancellationToken cancellationToken)
    {
        var household = await households.GetAsync(command.HouseholdId, cancellationToken);
        return household is null
            ? Result.Failure(HouseholdErrors.NotAMember)
            : household.RemoveMember(user.Id, command.PersonId, clock.GetUtcNow());
    }
}
