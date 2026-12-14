using FluentValidation;

namespace BudgetTracker.Application.Recurring.ListRecentlyPosted;

internal sealed class ListRecentlyPostedValidator : AbstractValidator<ListRecentlyPostedQuery>
{
    public ListRecentlyPostedValidator() =>
        RuleFor(x => x.Since).NotEqual(default(DateOnly)).WithMessage("'since' is required.");
}
