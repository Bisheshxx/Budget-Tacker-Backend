using BudgetTracker.Domain.Reports;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Reports.GetPeriodReport;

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
