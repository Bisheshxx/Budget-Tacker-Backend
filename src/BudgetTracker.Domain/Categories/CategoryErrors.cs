using BudgetTracker.Domain.SharedKernel;

namespace BudgetTracker.Domain.Categories;

public static class CategoryErrors
{
    public static Error NotFound { get; } =
        Error.NotFound("category.not-found", "That category does not exist.");

    public static Error ManageNotAllowed { get; } =
        Error.Forbidden("category.manage-not-allowed", "You are not allowed to manage categories in this group.");

    public static Error SystemReadonly { get; } =
        Error.Forbidden("category.system-readonly", "Built-in categories can't be changed or deleted.");

    public static Error NameTaken { get; } =
        Error.Conflict("category.name-taken", "A category with that name already exists in this group.");

    public static Error InUseByRecurring { get; } =
        Error.Conflict("category.in-use-by-recurring", "A recurring transaction still uses this category. Change or delete it first.");
}
