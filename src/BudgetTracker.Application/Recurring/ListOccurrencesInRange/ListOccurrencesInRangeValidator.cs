using FluentValidation;

namespace BudgetTracker.Application.Recurring.ListOccurrencesInRange;

internal sealed class ListOccurrencesInRangeValidator : AbstractValidator<ListOccurrencesInRangeQuery>
{
    public ListOccurrencesInRangeValidator()
    {
        RuleFor(x => x.Start).NotEqual(default(DateOnly)).WithMessage("'start' is required.");
        RuleFor(x => x.End).GreaterThan(x => x.Start).WithMessage("'end' must be after 'start'.");
    }
}
