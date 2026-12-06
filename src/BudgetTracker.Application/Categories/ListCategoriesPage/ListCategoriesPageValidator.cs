using BudgetTracker.Application.Abstractions;
using FluentValidation;

namespace BudgetTracker.Application.Categories.ListCategoriesPage;

internal sealed class ListCategoriesPageValidator : AbstractValidator<ListCategoriesPageQuery>
{
    public ListCategoriesPageValidator() => RuleFor(x => x.Limit).InclusiveBetween(1, Paging.MaxLimit);
}
