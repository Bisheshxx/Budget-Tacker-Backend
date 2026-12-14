using BudgetTracker.Application.Abstractions.Authorization;
using BudgetTracker.Domain.Categories;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Categories.UpdateCategory;

internal sealed class UpdateCategoryHandler(ICategoryRepository categories, IHouseholdAccess access)
    : ICommandHandler<UpdateCategoryCommand, Result<CategoryResponse>>
{
    public async ValueTask<Result<CategoryResponse>> Handle(UpdateCategoryCommand command, CancellationToken cancellationToken)
    {
        var found = await CategoryAccess.FindManageableAsync(categories, access, command.CategoryId, cancellationToken);
        if (found.IsFailure)
        {
            return found.Error;
        }

        var category = found.Value;
        var name = command.Name.Trim();
        if (await categories.NameExistsAsync(category.HouseholdId!.Value, name, category.Id, cancellationToken))
        {
            return CategoryErrors.NameTaken;
        }

        var updated = category.Update(name, command.ColorHex, command.Icon);
        return updated.IsFailure ? updated.Error : CategoryResponse.From(category);
    }
}
