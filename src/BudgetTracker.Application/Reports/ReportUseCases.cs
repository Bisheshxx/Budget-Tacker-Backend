using BudgetTracker.Application.Abstractions.Persistence;
using BudgetTracker.Domain.Reports;
using BudgetTracker.Domain.SharedKernel;
using FluentValidation;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace BudgetTracker.Application.Reports;

/// <summary>
/// The Period report: the current range against the previous one, the current range in 7-day slices, and the
/// current spend by category. Both ranges are half-open. The math is <see cref="ReportMath"/>.
/// </summary>
public sealed record GetPeriodReportQuery(
    Guid HouseholdId,
    DateOnly CurrentStart,
    DateOnly CurrentEnd,
    DateOnly PreviousStart,
    DateOnly PreviousEnd) : IQuery<Result<PeriodReport>>;

internal sealed class GetPeriodReportValidator : AbstractValidator<GetPeriodReportQuery>
{
    public const int MaxRangeDays = 400;

    public GetPeriodReportValidator()
    {
        RuleFor(x => x.CurrentStart).NotEqual(default(DateOnly)).WithMessage("'currentStart' is required.");
        RuleFor(x => x.PreviousStart).NotEqual(default(DateOnly)).WithMessage("'previousStart' is required.");
        RuleFor(x => x.CurrentEnd).GreaterThan(x => x.CurrentStart).WithMessage("'currentEnd' must be after 'currentStart'.");
        RuleFor(x => x.PreviousEnd).GreaterThan(x => x.PreviousStart).WithMessage("'previousEnd' must be after 'previousStart'.");
        RuleFor(x => x.CurrentEnd).Must((q, end) => end.DayNumber - q.CurrentStart.DayNumber <= MaxRangeDays)
            .WithMessage($"A range can cover at most {MaxRangeDays} days.");
        RuleFor(x => x.PreviousEnd).Must((q, end) => end.DayNumber - q.PreviousStart.DayNumber <= MaxRangeDays)
            .WithMessage($"A range can cover at most {MaxRangeDays} days.");
    }
}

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
