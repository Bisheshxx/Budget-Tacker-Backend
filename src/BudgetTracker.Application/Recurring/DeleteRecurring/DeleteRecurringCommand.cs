using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Recurring.DeleteRecurring;

/// <summary>Creator, Admin, or the delete toggle. Posted transactions survive, unlinked.</summary>
public sealed record DeleteRecurringCommand(Guid RecurringId) : ICommand<Result>;
