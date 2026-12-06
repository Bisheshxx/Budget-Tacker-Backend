using BudgetTracker.Application.Abstractions.Persistence;
using BudgetTracker.Domain.Households;
using Microsoft.EntityFrameworkCore;

namespace BudgetTracker.Application.Abstractions.Authorization;

/// <summary>The caller's active membership in one household: what the permission matrix needs.</summary>
public sealed record Membership(Guid HouseholdId, HouseholdRole Role, Permissions Permissions, bool IsPersonal, string TimeZone);

/// <summary>
/// The one place that answers "is the caller an active member of this household, and as what?". Household-routed
/// endpoints are guarded by its filter (403 <c>household.not-a-member</c>); row-routed handlers resolve the row's
/// household through it and answer 404 when the caller is not a member. Handlers never query membership themselves.
/// </summary>
public interface IHouseholdAccess
{
    /// <summary>The caller's active membership, or null (not a member, or no such household).</summary>
    Task<Membership?> FindAsync(Guid householdId, CancellationToken cancellationToken);

    /// <summary>The households the caller is an active member of.</summary>
    IQueryable<Guid> MyHouseholdIds();
}

internal sealed class HouseholdAccess(IReadDb db, ICurrentUser user) : IHouseholdAccess
{
    // One request rarely asks twice, but the endpoint filter and the handler both do; cache per scope.
    private readonly Dictionary<Guid, Membership?> _cache = [];

    public async Task<Membership?> FindAsync(Guid householdId, CancellationToken cancellationToken)
    {
        if (_cache.TryGetValue(householdId, out var cached))
        {
            return cached;
        }

        var actor = user.Id;
        var membership = await db.HouseholdMembers
            .Where(m => m.HouseholdId == householdId && m.ProfileId == actor && m.LeftAt == null)
            .Join(db.Households, m => m.HouseholdId, h => h.Id, (m, h) => new Membership(
                h.Id,
                m.Role,
                h.Settings.Permissions,
                h.PersonalOwnerId != null,
                h.Settings.TimeZone))
            .FirstOrDefaultAsync(cancellationToken);

        _cache[householdId] = membership;
        return membership;
    }

    public IQueryable<Guid> MyHouseholdIds()
    {
        var actor = user.Id;
        return db.HouseholdMembers.Where(m => m.ProfileId == actor && m.LeftAt == null).Select(m => m.HouseholdId);
    }
}
