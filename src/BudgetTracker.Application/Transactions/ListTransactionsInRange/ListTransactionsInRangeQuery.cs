using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Transactions.ListTransactionsInRange;

/// <summary>Every transaction in <c>[start, end)</c>, oldest first, up to the unpaged cap.</summary>
public sealed record ListTransactionsInRangeQuery(Guid HouseholdId, DateOnly Start, DateOnly End)
    : IQuery<Result<IReadOnlyList<TransactionResponse>>>;
