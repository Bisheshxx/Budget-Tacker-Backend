using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Abstractions.Persistence;
using BudgetTracker.Domain.SharedKernel;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace BudgetTracker.Application.Transactions.ListTransactionsPage;

internal sealed class ListTransactionsPageHandler(IReadDb db) : IQueryHandler<ListTransactionsPageQuery, Result<Page<TransactionResponse>>>
{
    private sealed record Position(DateOnly Date, Guid Id);

    public async ValueTask<Result<Page<TransactionResponse>>> Handle(ListTransactionsPageQuery query, CancellationToken cancellationToken)
    {
        if (!Paging.TryDecode<Position>(query.Cursor, out var after))
        {
            return Paging.InvalidCursor;
        }

        var rows = db.Transactions.Where(t => t.HouseholdId == query.HouseholdId);
        if (query.From is { } from)
        {
            rows = rows.Where(t => t.TransactionDate >= from);
        }

        if (query.To is { } to)
        {
            rows = rows.Where(t => t.TransactionDate < to);
        }

        if (after is not null)
        {
            rows = rows.Where(t => t.TransactionDate < after.Date || (t.TransactionDate == after.Date && t.Id.CompareTo(after.Id) < 0));
        }

        var items = await rows
            .OrderByDescending(t => t.TransactionDate)
            .ThenByDescending(t => t.Id)
            .Take(query.Limit + 1)
            .ToResponses(db)
            .ToListAsync(cancellationToken);

        var last = query.Limit - 1;
        var next = items.Count > query.Limit ? Paging.Encode(new Position(items[last].TransactionDate, items[last].Id)) : null;
        return new Page<TransactionResponse>(items.Take(query.Limit).ToList(), next);
    }
}
