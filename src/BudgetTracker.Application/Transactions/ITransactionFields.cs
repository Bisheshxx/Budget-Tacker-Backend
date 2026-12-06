using BudgetTracker.Domain.Transactions;

namespace BudgetTracker.Application.Transactions;

/// <summary>The editable fields, shared by create and update.</summary>
public interface ITransactionFields
{
    Guid? CategoryId { get; }

    TransactionType Type { get; }

    int AmountCents { get; }

    string? Note { get; }

    DateOnly TransactionDate { get; }
}
