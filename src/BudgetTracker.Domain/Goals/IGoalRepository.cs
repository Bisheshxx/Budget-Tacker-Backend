namespace BudgetTracker.Domain.Goals;

public interface IGoalRepository
{
    /// <summary>The goal, or null when it doesn't exist or belongs to someone else (both read as "not found").</summary>
    Task<Goal?> GetOwnedAsync(Guid id, Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Goal>> ListOwnedAsync(IReadOnlyCollection<Guid> ids, Guid userId, CancellationToken cancellationToken);

    Task<bool> ExistsAsync(Guid userId, GoalCadence cadence, DateOnly windowStart, CancellationToken cancellationToken);

    void Add(Goal goal);

    void Remove(Goal goal);
}
