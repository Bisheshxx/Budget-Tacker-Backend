using BudgetTracker.Domain.SharedKernel;

namespace BudgetTracker.Domain.Goals;

public static class GoalErrors
{
    public static Error NotFound { get; } =
        Error.NotFound("goal.not-found", "That goal does not exist.");

    public static Error AlreadyExists { get; } =
        Error.Conflict("goal.already-exists", "You already have a goal for this window. Edit it, or delete it to start again.");
}
