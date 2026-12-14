using BudgetTracker.Domain.SharedKernel;
using BudgetTracker.Domain.Transactions;
using Mediator;

namespace BudgetTracker.Application.Transactions.CreateTransaction;

/// <summary>A member records an entry by hand. Clients can never link one to a template.</summary>
public sealed record CreateTransactionCommand(
    Guid HouseholdId,
    Guid? CategoryId,
    TransactionType Type,
    int AmountCents,
    string? Note,
    DateOnly TransactionDate) : ICommand<Result<TransactionResponse>>, ITransactionFields;
