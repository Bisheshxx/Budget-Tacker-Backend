using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Goals.UpdateGoal;

/// <summary>All three terms. Allowed at any time, even after the window ended (the user is trusted, ADR 0015).</summary>
public sealed record UpdateGoalCommand(Guid GoalId, int LimitCents, string RewardName, int RewardCents)
    : ICommand<Result<GoalResponse>>, IGoalTerms;
