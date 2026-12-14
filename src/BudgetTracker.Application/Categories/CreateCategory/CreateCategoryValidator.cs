using FluentValidation;

namespace BudgetTracker.Application.Categories.CreateCategory;

internal sealed class CreateCategoryValidator : AbstractValidator<CreateCategoryCommand>
{
    public CreateCategoryValidator() => this.AddFieldRules();
}
