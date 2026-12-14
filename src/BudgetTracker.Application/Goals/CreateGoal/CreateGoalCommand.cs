using BudgetTracker.Domain.Goals;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Goals.CreateGoal;

/// <summary>A goal for the current window of <paramref name="Cadence"/>; the server picks the window.</summary>
public sealed record CreateGoalCommand(GoalCadence Cadence, int LimitCents, string RewardName, int RewardCents)
    : ICommand<Result<GoalResponse>>, IGoalTerms;
