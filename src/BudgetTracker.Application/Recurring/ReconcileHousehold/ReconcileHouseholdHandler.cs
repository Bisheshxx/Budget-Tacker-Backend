using BudgetTracker.Application.Abstractions.Authorization;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Recurring.ReconcileHousehold;

internal sealed class ReconcileHouseholdHandler(IRecurringReconciler reconciler, IHouseholdAccess access)
    : ICommandHandler<ReconcileHouseholdCommand, Result<ReconcileResponse>>
{
    public async ValueTask<Result<ReconcileResponse>> Handle(ReconcileHouseholdCommand command, CancellationToken cancellationToken)
    {
        if (await access.FindAsync(command.HouseholdId, cancellationToken) is null)
        {
            return HouseholdErrors.NotAMember;
        }

        return await reconciler.ReconcileHouseholdAsync(command.HouseholdId, cancellationToken);
    }
}
