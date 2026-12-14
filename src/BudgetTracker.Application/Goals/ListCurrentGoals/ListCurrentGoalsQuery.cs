using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Goals.ListCurrentGoals;

/// <summary>Always three rows, monthly, half-yearly and yearly, each with the caller's goal or null.</summary>
public sealed record ListCurrentGoalsQuery : IQuery<Result<IReadOnlyList<CurrentGoalWindowResponse>>>;
