using BudgetTracker.Application.Abstractions.Authorization;
using BudgetTracker.Application.Abstractions.Persistence;
using BudgetTracker.Domain.Recurring;
using BudgetTracker.Domain.SharedKernel;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace BudgetTracker.Application.Recurring.GetConfirmedHistory;

internal sealed class GetConfirmedHistoryHandler(IReadDb db, IHouseholdAccess access)
    : IQueryHandler<GetConfirmedHistoryQuery, Result<ConfirmedHistoryResponse>>
{
    public async ValueTask<Result<ConfirmedHistoryResponse>> Handle(GetConfirmedHistoryQuery query, CancellationToken cancellationToken)
    {
        var householdId = await db.RecurringTransactions
            .Where(r => r.Id == query.RecurringId)
            .Select(r => (Guid?)r.HouseholdId)
            .FirstOrDefaultAsync(cancellationToken);
        if (householdId is null || await access.FindAsync(householdId.Value, cancellationToken) is null)
        {
            return RecurringErrors.NotFound;
        }

        var any = await db.RecurringOccurrences.AnyAsync(
            o => o.RecurringTransactionId == query.RecurringId && o.Status == OccurrenceStatus.Confirmed,
            cancellationToken);
        return new ConfirmedHistoryResponse(any);
    }
}
