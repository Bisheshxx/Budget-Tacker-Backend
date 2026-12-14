using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Abstractions.Persistence;
using BudgetTracker.Application.Transactions;
using BudgetTracker.Domain.Recurring;
using BudgetTracker.Domain.SharedKernel;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace BudgetTracker.Application.Recurring.ListRecentlyPosted;

internal sealed class ListRecentlyPostedHandler(IReadDb db) : IQueryHandler<ListRecentlyPostedQuery, Result<IReadOnlyList<RecentlyPostedItem>>>
{
    public async ValueTask<Result<IReadOnlyList<RecentlyPostedItem>>> Handle(ListRecentlyPostedQuery query, CancellationToken cancellationToken)
    {
        var templates = db.RecurringTransactions.Where(r => r.HouseholdId == query.HouseholdId);
        var occurrences = await db.RecurringOccurrences
            .Where(o => o.Status == OccurrenceStatus.Confirmed && o.OccurrenceDate >= query.Since && o.TransactionId != null)
            .Join(templates, o => o.RecurringTransactionId, r => r.Id, (o, r) => o)
            .OrderByDescending(o => o.OccurrenceDate)
            .ThenBy(o => o.Id)
            .Take(Paging.MaxUnpagedRows)
            .Select(o => new RecurringOccurrenceResponse(o.Id, o.RecurringTransactionId, o.OccurrenceDate, o.Status, o.TransactionId, o.CreatedAt))
            .ToListAsync(cancellationToken);

        var templateIds = occurrences.Select(o => o.RecurringTransactionId).Distinct().ToList();
        var transactionIds = occurrences.Select(o => o.TransactionId!.Value).ToList();
        var templateRows = await templates.Where(r => templateIds.Contains(r.Id)).ToRows().ToDictionaryAsync(r => r.Id, cancellationToken);
        var transactionRows = await db.Transactions
            .Where(t => t.HouseholdId == query.HouseholdId && transactionIds.Contains(t.Id))
            .ToResponses(db)
            .ToDictionaryAsync(t => t.Id, cancellationToken);

        return occurrences
            .Where(o => transactionRows.ContainsKey(o.TransactionId!.Value))
            .Select(o => new RecentlyPostedItem(
                o,
                RecurringTransactionResponse.From(templateRows[o.RecurringTransactionId]),
                transactionRows[o.TransactionId!.Value]))
            .ToList();
    }
}
