using BudgetTracker.Application.Abstractions.Persistence;
using BudgetTracker.Domain.Reports;
using BudgetTracker.Domain.SharedKernel;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace BudgetTracker.Application.Reports.GetPeriodReport;

internal sealed class GetPeriodReportHandler(IReadDb db) : IQueryHandler<GetPeriodReportQuery, Result<PeriodReport>>
{
    public async ValueTask<Result<PeriodReport>> Handle(GetPeriodReportQuery query, CancellationToken cancellationToken)
    {
        var current = await EntriesAsync(query.HouseholdId, query.CurrentStart, query.CurrentEnd, cancellationToken);
        var previous = await EntriesAsync(query.HouseholdId, query.PreviousStart, query.PreviousEnd, cancellationToken);
        return ReportMath.Compute(current, previous, query.CurrentStart, query.CurrentEnd);
    }

    // Oldest first, like listInRange, so ties in the math break the same way as in the frontend.
    private Task<List<ReportEntry>> EntriesAsync(Guid householdId, DateOnly start, DateOnly end, CancellationToken cancellationToken) =>
        db.Transactions
            .Where(t => t.HouseholdId == householdId && t.TransactionDate >= start && t.TransactionDate < end)
            .OrderBy(t => t.TransactionDate)
            .ThenBy(t => t.Id)
            .Select(t => new ReportEntry(t.CategoryId, t.Type, t.AmountCents, t.TransactionDate))
            .ToListAsync(cancellationToken);
}
