using BudgetTracker.Application.Abstractions.Authorization;
using BudgetTracker.Application.Abstractions.Persistence;
using BudgetTracker.Domain.SharedKernel;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace BudgetTracker.Application.Recurring.ListOccurrencesInRange;

internal sealed class ListOccurrencesInRangeHandler(IReadDb db, IHouseholdAccess access)
    : IQueryHandler<ListOccurrencesInRangeQuery, Result<IReadOnlyList<RecurringOccurrenceResponse>>>
{
    public async ValueTask<Result<IReadOnlyList<RecurringOccurrenceResponse>>> Handle(ListOccurrencesInRangeQuery query, CancellationToken cancellationToken)
    {
        if (query.Ids.Count > RecurringRequestErrors.MaxIds)
        {
            return RecurringRequestErrors.TooManyIds;
        }

        var ids = query.Ids.Distinct().ToList();
        var mine = access.MyHouseholdIds();
        List<RecurringOccurrenceResponse> occurrences = await db.RecurringOccurrences
            .Where(o => ids.Contains(o.RecurringTransactionId) && o.OccurrenceDate >= query.Start && o.OccurrenceDate < query.End)
            .Where(o => db.RecurringTransactions.Any(r => r.Id == o.RecurringTransactionId && mine.Contains(r.HouseholdId)))
            .OrderBy(o => o.OccurrenceDate)
            .ThenBy(o => o.Id)
            .Select(o => new RecurringOccurrenceResponse(o.Id, o.RecurringTransactionId, o.OccurrenceDate, o.Status, o.TransactionId, o.CreatedAt))
            .ToListAsync(cancellationToken);
        return occurrences;
    }
}
