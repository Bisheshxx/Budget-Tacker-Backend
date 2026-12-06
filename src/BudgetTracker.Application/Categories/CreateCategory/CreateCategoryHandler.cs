using BudgetTracker.Application.Abstractions.Authorization;
using BudgetTracker.Domain.Categories;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Categories.CreateCategory;

internal sealed class CreateCategoryHandler(ICategoryRepository categories, IHouseholdAccess access, TimeProvider clock)
    : ICommandHandler<CreateCategoryCommand, Result<CategoryResponse>>
{
    public async ValueTask<Result<CategoryResponse>> Handle(CreateCategoryCommand command, CancellationToken cancellationToken)
    {
        var membership = await access.FindAsync(command.HouseholdId, cancellationToken);
        if (membership is null)
        {
            return HouseholdErrors.NotAMember;
        }

        if (!HouseholdPolicy.CanManageCategories(membership.Role, membership.Permissions))
        {
            return CategoryErrors.ManageNotAllowed;
        }

        var name = command.Name.Trim();
        if (await categories.NameExistsAsync(command.HouseholdId, name, null, cancellationToken))
        {
            return CategoryErrors.NameTaken;
        }

        var category = Category.CreateCustom(Guid.CreateVersion7(), command.HouseholdId, name, command.ColorHex, command.Icon, clock.GetUtcNow());
        categories.Add(category);
        return CategoryResponse.From(category);
    }
}
