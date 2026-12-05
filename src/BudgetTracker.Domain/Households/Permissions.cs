namespace BudgetTracker.Domain.Households;

/// <summary>
/// What Contributors may do, switched by the Admin (who can always do all of it). Adding entries and
/// editing or deleting your own are never restricted.
/// </summary>
public sealed record Permissions(
    bool ContributorsCanEditOthers,
    bool ContributorsCanDeleteOthers,
    bool ContributorsCanManageCategories,
    bool ContributorsCanInvite)
{
    /// <summary>ADR 0012 defaults: edit others on, delete others off, manage categories on, invite off.</summary>
    public static Permissions Defaults { get; } = new(true, false, true, false);
}
