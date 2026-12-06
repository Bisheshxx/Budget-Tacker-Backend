using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Categories.DeleteCategory;

/// <summary>Transactions fall back to Uncategorized; a category a template still uses is refused.</summary>
public sealed record DeleteCategoryCommand(Guid CategoryId) : ICommand<Result>;
