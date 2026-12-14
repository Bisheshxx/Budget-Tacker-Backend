using BudgetTracker.Domain.SharedKernel;

namespace BudgetTracker.Domain.Households;

/// <summary>A single-use, 7-day invite. Only the token's hash is stored; the token itself is shown once.</summary>
public sealed class HouseholdInvite : Entity<Guid>
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    private HouseholdInvite()
    {
    }

    internal HouseholdInvite(Guid householdId, string tokenHash, Guid createdBy, DateTimeOffset now)
        : base(Guid.CreateVersion7())
    {
        HouseholdId = householdId;
        TokenHash = tokenHash;
        CreatedBy = createdBy;
        CreatedAt = now;
        ExpiresAt = now + Lifetime;
    }

    public Guid HouseholdId { get; private set; }

    public string TokenHash { get; private set; } = string.Empty;

    public Guid CreatedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? UsedAt { get; private set; }

    public Guid? UsedBy { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public bool IsUsable(DateTimeOffset now) => UsedAt is null && RevokedAt is null && now < ExpiresAt;

    internal void Use(Guid by, DateTimeOffset at)
    {
        UsedAt = at;
        UsedBy = by;
    }

    internal void Revoke(DateTimeOffset at) => RevokedAt = at;
}
