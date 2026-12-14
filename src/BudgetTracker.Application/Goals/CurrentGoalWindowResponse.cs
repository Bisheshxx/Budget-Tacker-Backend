using BudgetTracker.Domain.Goals;

namespace BudgetTracker.Application.Goals;

/// <summary>One current window per cadence, with the caller's goal for it, or null when none is set yet.</summary>
public sealed record CurrentGoalWindowResponse(GoalCadence Cadence, DateOnly WindowStart, DateOnly WindowEnd, GoalResponse? Goal);
