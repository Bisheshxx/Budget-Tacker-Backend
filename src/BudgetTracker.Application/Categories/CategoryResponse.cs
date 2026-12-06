using System.Linq.Expressions;
using BudgetTracker.Domain.Categories;

namespace BudgetTracker.Application.Categories;

/// <summary>A category on the wire. <c>HouseholdId</c> is null for system categories (the port's old <c>userId</c>).</summary>
public sealed record CategoryResponse(
    Guid Id,
    Guid? HouseholdId,
    string Name,
    string ColorHex,
    string? Icon,
    bool IsSystem,
    bool IsDefault,
    DateTimeOffset CreatedAt)
{
    internal static readonly Expression<Func<Category, CategoryResponse>> Projection = c =>
        new CategoryResponse(c.Id, c.HouseholdId, c.Name, c.ColorHex, c.Icon, c.IsSystem, c.IsDefault, c.CreatedAt);

    private static readonly Func<Category, CategoryResponse> Map = Projection.Compile();

    internal static CategoryResponse From(Category c) => Map(c);
}
