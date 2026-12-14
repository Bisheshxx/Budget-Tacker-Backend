using BudgetTracker.Application.Abstractions;
using FluentValidation;

namespace BudgetTracker.Application.Goals.ListGoalsPage;

internal sealed class ListGoalsPageValidator : AbstractValidator<ListGoalsPageQuery>
{
    public ListGoalsPageValidator() => RuleFor(x => x.Limit).InclusiveBetween(1, Paging.MaxLimit);
}
