using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Households.LeaveHousehold;

/// <summary>The last member out deletes the household, and must say so with <c>DeleteIfLast</c>.</summary>
public sealed record LeaveHouseholdCommand(Guid HouseholdId, bool DeleteIfLast) : ICommand<Result>;
