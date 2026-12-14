using BudgetTracker.Application.Abstractions;
using FluentValidation;

namespace BudgetTracker.Application.Transactions.ListTransactionsPage;

internal sealed class ListTransactionsPageValidator : AbstractValidator<ListTransactionsPageQuery>
{
    public ListTransactionsPageValidator()
    {
        RuleFor(x => x.Limit).InclusiveBetween(1, Paging.MaxLimit);
        RuleFor(x => x.To).GreaterThan(x => x.From).When(x => x.From is not null && x.To is not null).WithMessage("'to' must be after 'from'.");
    }
}
