using BudgetTracker.Application.Abstractions.Behaviors;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Recurring.ReconcileHousehold;

/// <summary>Not used by the app: posting is server-owned. Any member may run it; idempotent.</summary>
public sealed record ReconcileHouseholdCommand(Guid HouseholdId) : ICommand<Result<ReconcileResponse>>, INoTransaction;
