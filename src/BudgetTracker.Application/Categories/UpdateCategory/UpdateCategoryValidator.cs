using FluentValidation;

namespace BudgetTracker.Application.Categories.UpdateCategory;

internal sealed class UpdateCategoryValidator : AbstractValidator<UpdateCategoryCommand>
{
    public UpdateCategoryValidator() => this.AddFieldRules();
}
