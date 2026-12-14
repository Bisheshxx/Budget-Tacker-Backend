using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Goals.MarkGoalsCelebrated;

/// <summary>
/// The congratulation dialog was dismissed: stamp these goals so it never shows them again. Ids that aren't the
/// caller's, or are already stamped, are ignored, so repeating the call is harmless.
/// </summary>
public sealed record MarkGoalsCelebratedCommand(IReadOnlyList<Guid> GoalIds) : ICommand<Result>;
