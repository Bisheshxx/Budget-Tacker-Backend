using FluentValidation;

namespace BudgetTracker.Application.Reports.GetPeriodReport;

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
