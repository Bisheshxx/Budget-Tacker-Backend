using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Recurring.DeactivateRecurring;

/// <summary>Creator, Admin, or the edit toggle. Idempotent; history stays.</summary>
public sealed record DeactivateRecurringCommand(Guid RecurringId) : ICommand<Result<RecurringTransactionResponse>>;
