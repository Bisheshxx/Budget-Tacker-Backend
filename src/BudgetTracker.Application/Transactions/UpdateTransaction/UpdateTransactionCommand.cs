using BudgetTracker.Domain.SharedKernel;
using BudgetTracker.Domain.Transactions;
using Mediator;

namespace BudgetTracker.Application.Transactions.UpdateTransaction;

/// <summary>Author, Admin, or the edit toggle. <c>Version</c> must match (optimistic concurrency).</summary>
public sealed record UpdateTransactionCommand(
    Guid TransactionId,
    Guid? CategoryId,
    TransactionType Type,
    int AmountCents,
    string? Note,
    DateOnly TransactionDate,
    int Version) : ICommand<Result<TransactionResponse>>, ITransactionFields;
