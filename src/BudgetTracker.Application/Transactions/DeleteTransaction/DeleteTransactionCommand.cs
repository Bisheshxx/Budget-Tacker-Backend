using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Transactions.DeleteTransaction;

/// <summary>
/// Author, Admin, or the delete toggle. An entry posted by a template is undone, not just deleted: its occurrence
/// flips to skipped in the same transaction, so the next reconcile never re-posts it.
/// </summary>
public sealed record DeleteTransactionCommand(Guid TransactionId) : ICommand<Result>;
