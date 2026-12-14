using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Abstractions.Persistence;
using BudgetTracker.Domain.SharedKernel;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace BudgetTracker.Application.Categories.ListCategoriesPage;

internal sealed class ListCategoriesPageHandler(IReadDb db) : IQueryHandler<ListCategoriesPageQuery, Result<Page<CategoryResponse>>>
{
    private sealed record Position(DateTimeOffset CreatedAt, Guid Id);

    public async ValueTask<Result<Page<CategoryResponse>>> Handle(ListCategoriesPageQuery query, CancellationToken cancellationToken)
    {
        if (!Paging.TryDecode<Position>(query.Cursor, out var after))
        {
            return Paging.InvalidCursor;
        }

        var rows = db.Categories.Where(c => c.IsSystem || c.HouseholdId == query.HouseholdId);
        if (after is not null)
        {
            rows = rows.Where(c => c.CreatedAt < after.CreatedAt || (c.CreatedAt == after.CreatedAt && c.Id.CompareTo(after.Id) < 0));
        }

        var items = await rows
            .OrderByDescending(c => c.CreatedAt)
            .ThenByDescending(c => c.Id)
            .Take(query.Limit + 1)
            .Select(CategoryResponse.Projection)
            .ToListAsync(cancellationToken);

        var next = items.Count > query.Limit ? Paging.Encode(new Position(items[query.Limit - 1].CreatedAt, items[query.Limit - 1].Id)) : null;
        return new Page<CategoryResponse>(items.Take(query.Limit).ToList(), next);
    }
}
