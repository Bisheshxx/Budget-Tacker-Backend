using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Categories.ListCategories;

/// <summary>System categories plus the household's own, name-ordered.</summary>
public sealed record ListCategoriesQuery(Guid HouseholdId) : IQuery<Result<IReadOnlyList<CategoryResponse>>>;
