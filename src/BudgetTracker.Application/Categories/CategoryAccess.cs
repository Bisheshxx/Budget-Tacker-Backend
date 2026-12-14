using BudgetTracker.Application.Abstractions.Authorization;
using BudgetTracker.Domain.Categories;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.SharedKernel;

namespace BudgetTracker.Application.Categories;

internal static class CategoryAccess
{
    /// <summary>
    /// Loads a category the caller may change. A system category is visible to everyone, so it answers
    /// <c>system-readonly</c>; another household's category is invisible (404).
    /// </summary>
    public static async Task<Result<Category>> FindManageableAsync(
        ICategoryRepository categories,
        IHouseholdAccess access,
        Guid categoryId,
        CancellationToken cancellationToken)
    {
        var category = await categories.GetAsync(categoryId, cancellationToken);
        if (category is null)
        {
            return CategoryErrors.NotFound;
        }

        if (category.IsSystem)
        {
            return CategoryErrors.SystemReadonly;
        }

        var membership = await access.FindAsync(category.HouseholdId!.Value, cancellationToken);
        if (membership is null)
        {
            return CategoryErrors.NotFound;
        }

        return HouseholdPolicy.CanManageCategories(membership.Role, membership.Permissions)
            ? category
            : CategoryErrors.ManageNotAllowed;
    }
}
