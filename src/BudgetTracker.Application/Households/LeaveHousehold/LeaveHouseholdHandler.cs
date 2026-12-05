using BudgetTracker.Application.Abstractions;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Households.LeaveHousehold;

internal sealed class LeaveHouseholdHandler(IHouseholdRepository households, ICurrentUser user, TimeProvider clock)
    : ICommandHandler<LeaveHouseholdCommand, Result>
{
    public async ValueTask<Result> Handle(LeaveHouseholdCommand command, CancellationToken cancellationToken)
    {
        var household = await households.GetAsync(command.HouseholdId, cancellationToken);
        if (household is null)
        {
            return Result.Failure(HouseholdErrors.NotAMember);
        }

        var left = household.Leave(user.Id, command.DeleteIfLast, clock.GetUtcNow());
        if (left.IsFailure)
        {
            return Result.Failure(left.Error);
        }

        if (left.Value == LeaveOutcome.HouseholdDeleted)
        {
            households.Remove(household);
        }

        return Result.Success();
    }
}
