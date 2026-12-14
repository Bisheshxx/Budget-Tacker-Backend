using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Goals.DeleteGoal;

/// <summary>Frees the window's slot, so a new goal can be set for it.</summary>
public sealed record DeleteGoalCommand(Guid GoalId) : ICommand<Result>;
