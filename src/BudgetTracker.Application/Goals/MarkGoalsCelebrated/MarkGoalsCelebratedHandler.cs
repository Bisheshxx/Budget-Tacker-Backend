using BudgetTracker.Application.Abstractions;
using BudgetTracker.Domain.Goals;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Goals.MarkGoalsCelebrated;

internal sealed class MarkGoalsCelebratedHandler(IGoalRepository goals, ICurrentUser user, TimeProvider clock)
    : ICommandHandler<MarkGoalsCelebratedCommand, Result>
{
    public const int MaxIds = 20;

    public static Error TooManyIds { get; } =
        Error.Validation("request.too-many-ids", $"Send at most {MaxIds} goals at a time.");

    public async ValueTask<Result> Handle(MarkGoalsCelebratedCommand command, CancellationToken cancellationToken)
    {
        var ids = command.GoalIds.Distinct().ToList();
        if (ids.Count > MaxIds)
        {
            return Result.Failure(TooManyIds);
        }

        var now = clock.GetUtcNow();
        foreach (var goal in await goals.ListOwnedAsync(ids, user.Id, cancellationToken))
        {
            goal.MarkCelebrated(now);
        }

        return Result.Success();
    }
}
