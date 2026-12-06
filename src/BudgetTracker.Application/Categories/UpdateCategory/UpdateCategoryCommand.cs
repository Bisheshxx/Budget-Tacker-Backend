using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Categories.UpdateCategory;

public sealed record UpdateCategoryCommand(Guid CategoryId, string Name, string ColorHex, string? Icon)
    : ICommand<Result<CategoryResponse>>, ICategoryFields;
