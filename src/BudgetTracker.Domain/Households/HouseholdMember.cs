using BudgetTracker.Domain.SharedKernel;

namespace BudgetTracker.Domain.Households;

/// <summary>
/// One person's membership in a household. Soft-ended (<see cref="LeftAt"/>), never deleted, so the entries
/// they wrote keep an author. A person who rejoins gets a new membership row.
/// </summary>
public sealed class HouseholdMember : Entity<Guid>
{
    private HouseholdMember()
    {
    }

    internal HouseholdMember(Guid householdId, Guid profileId, HouseholdRole role, DateTimeOffset joinedAt)
        : base(Guid.CreateVersion7())
    {
        HouseholdId = householdId;
        ProfileId = profileId;
        Role = role;
        JoinedAt = joinedAt;
    }

    public Guid HouseholdId { get; private set; }

    public Guid ProfileId { get; private set; }

    public HouseholdRole Role { get; internal set; }

    public DateTimeOffset JoinedAt { get; private set; }

    public DateTimeOffset? LeftAt { get; private set; }

    public bool IsActive => LeftAt is null;

    internal void End(DateTimeOffset at) => LeftAt = at;
}
