namespace BudgetTracker.Application.Abstractions.Persistence;

/// <summary>Commits a command's changes. Only the unit-of-work behavior calls this; handlers never do.</summary>
public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken);
}
