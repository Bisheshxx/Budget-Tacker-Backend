using BudgetTracker.Application.Abstractions;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Transactions.ListTransactionsPage;

/// <summary>Newest first, keyset on <c>(transactionDate, id)</c>, optionally within <c>[from, to)</c>.</summary>
public sealed record ListTransactionsPageQuery(Guid HouseholdId, DateOnly? From, DateOnly? To, int Limit, string? Cursor)
    : IQuery<Result<Page<TransactionResponse>>>;
