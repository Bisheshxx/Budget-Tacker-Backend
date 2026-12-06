using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Categories.CreateCategory;

public sealed record CreateCategoryCommand(Guid HouseholdId, string Name, string ColorHex, string? Icon)
    : ICommand<Result<CategoryResponse>>, ICategoryFields;
