using BudgetTracker.Application.Abstractions;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Categories.ListCategoriesPage;

/// <summary>Newest-created first, keyset on <c>(createdAt, id)</c>.</summary>
public sealed record ListCategoriesPageQuery(Guid HouseholdId, int Limit, string? Cursor) : IQuery<Result<Page<CategoryResponse>>>;
