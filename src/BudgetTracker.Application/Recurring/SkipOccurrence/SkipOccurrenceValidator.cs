using FluentValidation;

namespace BudgetTracker.Application.Recurring.SkipOccurrence;

internal sealed class SkipOccurrenceValidator : AbstractValidator<SkipOccurrenceCommand>
{
    public SkipOccurrenceValidator() =>
        RuleFor(x => x.OccurrenceDate).NotEqual(default(DateOnly)).WithMessage("Choose the date to skip.");
}
