using BudgetTracker.Application.Abstractions.Authorization;
using BudgetTracker.Domain.Categories;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Categories.DeleteCategory;

internal sealed class DeleteCategoryHandler(ICategoryRepository categories, IHouseholdAccess access)
    : ICommandHandler<DeleteCategoryCommand, Result>
{
    public async ValueTask<Result> Handle(DeleteCategoryCommand command, CancellationToken cancellationToken)
    {
        var found = await CategoryAccess.FindManageableAsync(categories, access, command.CategoryId, cancellationToken);
        if (found.IsFailure)
        {
            return Result.Failure(found.Error);
        }

        if (await categories.IsUsedByRecurringAsync(found.Value.Id, cancellationToken))
        {
            return Result.Failure(CategoryErrors.InUseByRecurring);
        }

        categories.Remove(found.Value);
        return Result.Success();
    }
}
