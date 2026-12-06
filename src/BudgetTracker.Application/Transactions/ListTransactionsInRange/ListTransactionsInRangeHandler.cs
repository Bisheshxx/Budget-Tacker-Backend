using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Abstractions.Persistence;
using BudgetTracker.Domain.SharedKernel;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace BudgetTracker.Application.Transactions.ListTransactionsInRange;

internal sealed class ListTransactionsInRangeHandler(IReadDb db)
    : IQueryHandler<ListTransactionsInRangeQuery, Result<IReadOnlyList<TransactionResponse>>>
{
    public async ValueTask<Result<IReadOnlyList<TransactionResponse>>> Handle(ListTransactionsInRangeQuery query, CancellationToken cancellationToken)
    {
        var items = await db.Transactions
            .Where(t => t.HouseholdId == query.HouseholdId && t.TransactionDate >= query.Start && t.TransactionDate < query.End)
            .OrderBy(t => t.TransactionDate)
            .ThenBy(t => t.Id)
            .Take(Paging.MaxUnpagedRows + 1)
            .ToResponses(db)
            .ToListAsync(cancellationToken);

        return items.Count > Paging.MaxUnpagedRows ? Paging.RangeTooLarge : items;
    }
}
