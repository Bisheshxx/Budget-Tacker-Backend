using FluentValidation;

namespace BudgetTracker.Application.Transactions.ListTransactionsInRange;

internal sealed class ListTransactionsInRangeValidator : AbstractValidator<ListTransactionsInRangeQuery>
{
    public ListTransactionsInRangeValidator()
    {
        RuleFor(x => x.Start).NotEqual(default(DateOnly)).WithMessage("'start' is required.");
        RuleFor(x => x.End).GreaterThan(x => x.Start).WithMessage("'end' must be after 'start'.");
    }
}
