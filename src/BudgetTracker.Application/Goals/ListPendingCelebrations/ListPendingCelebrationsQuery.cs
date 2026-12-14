using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Goals.ListPendingCelebrations;

/// <summary>Goals whose window has ended, that are met right now, and whose dialog hasn't been dismissed.</summary>
public sealed record ListPendingCelebrationsQuery : IQuery<Result<IReadOnlyList<GoalResponse>>>;
