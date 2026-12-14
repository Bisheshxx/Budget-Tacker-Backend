using BudgetTracker.Application.Abstractions.Persistence;
using BudgetTracker.Domain.SharedKernel;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace BudgetTracker.Application.Categories.ListCategories;

internal sealed class ListCategoriesHandler(IReadDb db) : IQueryHandler<ListCategoriesQuery, Result<IReadOnlyList<CategoryResponse>>>
{
    public async ValueTask<Result<IReadOnlyList<CategoryResponse>>> Handle(ListCategoriesQuery query, CancellationToken cancellationToken)
    {
        List<CategoryResponse> categories = await db.Categories
            .Where(c => c.IsSystem || c.HouseholdId == query.HouseholdId)
            .OrderBy(c => c.Name)
            .ThenBy(c => c.Id)
            .Select(CategoryResponse.Projection)
            .ToListAsync(cancellationToken);
        return categories;
    }
}
