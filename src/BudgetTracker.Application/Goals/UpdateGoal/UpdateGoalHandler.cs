using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Abstractions.Persistence;
using BudgetTracker.Domain.Goals;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Goals.UpdateGoal;

internal sealed class UpdateGoalHandler(IGoalRepository goals, IReadDb db, ICurrentUser user, TimeProvider clock)
    : ICommandHandler<UpdateGoalCommand, Result<GoalResponse>>
{
    public async ValueTask<Result<GoalResponse>> Handle(UpdateGoalCommand command, CancellationToken cancellationToken)
    {
        var goal = await goals.GetOwnedAsync(command.GoalId, user.Id, cancellationToken);
        if (goal is null)
        {
            return GoalErrors.NotFound;
        }

        var now = clock.GetUtcNow();
        var ledger = await GoalReads.LedgerAsync(db, user.Id, now, cancellationToken);
        if (ledger is null)
        {
            return GoalReads.NoPersonalHousehold;
        }

        goal.Update(command.LimitCents, command.RewardName, command.RewardCents, now);

        var spent = await GoalReads.SpentAsync(db, ledger.HouseholdId, goal.Window, cancellationToken);
        return GoalResponse.From(goal, spent, ledger);
    }
}
