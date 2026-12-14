using BudgetTracker.Application.Abstractions;
using BudgetTracker.Domain.Goals;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Goals.DeleteGoal;

internal sealed class DeleteGoalHandler(IGoalRepository goals, ICurrentUser user) : ICommandHandler<DeleteGoalCommand, Result>
{
    public async ValueTask<Result> Handle(DeleteGoalCommand command, CancellationToken cancellationToken)
    {
        var goal = await goals.GetOwnedAsync(command.GoalId, user.Id, cancellationToken);
        if (goal is null)
        {
            return Result.Failure(GoalErrors.NotFound);
        }

        goals.Remove(goal);
        return Result.Success();
    }
}
