namespace BudgetTracker.Domain.Households;

/// <summary>Aggregate persistence for commands. Queries never use this; they project from <c>IReadDb</c>.</summary>
public interface IHouseholdRepository
{
    /// <summary>Loads the household with its members and invites, or null when it does not exist.</summary>
    Task<Household?> GetAsync(Guid id, CancellationToken cancellationToken);

    void Add(Household household);

    void Remove(Household household);
}
