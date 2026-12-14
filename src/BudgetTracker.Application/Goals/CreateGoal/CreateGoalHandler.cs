using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Abstractions.Persistence;
using BudgetTracker.Domain.Goals;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Goals.CreateGoal;

internal sealed class CreateGoalHandler(IGoalRepository goals, IReadDb db, ICurrentUser user, TimeProvider clock)
    : ICommandHandler<CreateGoalCommand, Result<GoalResponse>>
{
    public async ValueTask<Result<GoalResponse>> Handle(CreateGoalCommand command, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var ledger = await GoalReads.LedgerAsync(db, user.Id, now, cancellationToken);
        if (ledger is null)
        {
            return GoalReads.NoPersonalHousehold;
        }

        var window = GoalWindow.For(command.Cadence, ledger.Today, ledger.PeriodStartDay);
        if (await goals.ExistsAsync(user.Id, command.Cadence, window.Start, cancellationToken))
        {
            return GoalErrors.AlreadyExists;
        }

        var goal = Goal.Create(Guid.CreateVersion7(), user.Id, command.Cadence, window, command.LimitCents, command.RewardName, command.RewardCents, now);
        goals.Add(goal);

        var spent = await GoalReads.SpentAsync(db, ledger.HouseholdId, window, cancellationToken);
        return GoalResponse.From(goal, spent, ledger);
    }
}
