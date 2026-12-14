namespace BudgetTracker.Domain.Households;

/// <summary>Aggregate persistence for commands. Queries never use this; they project from <c>IReadDb</c>.</summary>
public interface IHouseholdRepository
{
    /// <summary>Loads the household with its members and invites, or null when it does not exist.</summary>
    Task<Household?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The Personal household owned by <paramref name="ownerId"/>.</summary>
    Task<Household?> GetPersonalAsync(Guid ownerId, CancellationToken cancellationToken);

    /// <summary>The household that owns the invite with this id.</summary>
    Task<Household?> GetByInviteIdAsync(Guid inviteId, CancellationToken cancellationToken);

    /// <summary>The household that owns the invite with this token hash.</summary>
    Task<Household?> GetByInviteTokenHashAsync(string tokenHash, CancellationToken cancellationToken);

    void Add(Household household);

    void Remove(Household household);
}
