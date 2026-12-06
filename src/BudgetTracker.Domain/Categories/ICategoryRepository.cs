namespace BudgetTracker.Domain.Categories;

public interface ICategoryRepository
{
    Task<Category?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> NameExistsAsync(Guid householdId, string name, Guid? exceptId, CancellationToken cancellationToken);

    Task<bool> IsUsedByRecurringAsync(Guid categoryId, CancellationToken cancellationToken);

    void Add(Category category);

    void Remove(Category category);
}
