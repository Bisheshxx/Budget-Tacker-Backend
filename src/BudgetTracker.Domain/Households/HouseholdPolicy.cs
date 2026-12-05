namespace BudgetTracker.Domain.Households;

/// <summary>
/// The permission matrix: role x toggles x authorship. Pure and I/O-free; handlers call it explicitly after
/// loading the actor's membership. An entry with no author (<c>null</c>, auto-posted by a recurring template)
/// matches nobody, so only the Admin or the matching toggle may touch it (Q8).
/// </summary>
public static class HouseholdPolicy
{
    public static bool CanEditEntry(HouseholdRole role, Permissions permissions, Guid actor, Guid? author) =>
        role == HouseholdRole.Admin || author == actor || permissions.ContributorsCanEditOthers;

    public static bool CanDeleteEntry(HouseholdRole role, Permissions permissions, Guid actor, Guid? author) =>
        role == HouseholdRole.Admin || author == actor || permissions.ContributorsCanDeleteOthers;

    public static bool CanManageCategories(HouseholdRole role, Permissions permissions) =>
        role == HouseholdRole.Admin || permissions.ContributorsCanManageCategories;

    public static bool CanInvite(HouseholdRole role, Permissions permissions) =>
        role == HouseholdRole.Admin || permissions.ContributorsCanInvite;

    /// <summary>Update, deactivate and skip: the template's creator, the Admin, or the edit toggle.</summary>
    public static bool CanChangeTemplate(HouseholdRole role, Permissions permissions, Guid actor, Guid? creator) =>
        CanEditEntry(role, permissions, actor, creator);

    /// <summary>Delete: the template's creator, the Admin, or the delete toggle.</summary>
    public static bool CanDeleteTemplate(HouseholdRole role, Permissions permissions, Guid actor, Guid? creator) =>
        CanDeleteEntry(role, permissions, actor, creator);
}
