using BudgetTracker.Application.Abstractions.Persistence;
using BudgetTracker.Domain.SharedKernel;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace BudgetTracker.Application.Recurring.ListRecurring;

internal sealed class ListRecurringHandler(IReadDb db) : IQueryHandler<ListRecurringQuery, Result<IReadOnlyList<RecurringTransactionResponse>>>
{
    public async ValueTask<Result<IReadOnlyList<RecurringTransactionResponse>>> Handle(ListRecurringQuery query, CancellationToken cancellationToken)
    {
        var rows = db.RecurringTransactions.Where(r => r.HouseholdId == query.HouseholdId);
        if (query.Active is { } active)
        {
            rows = rows.Where(r => r.Active == active);
        }

        var list = await rows
            .OrderByDescending(r => r.Active)
            .ThenBy(r => r.CreatedAt)
            .ThenBy(r => r.Id)
            .ToRows()
            .ToListAsync(cancellationToken);
        return list.Select(RecurringTransactionResponse.From).ToList();
    }
}
