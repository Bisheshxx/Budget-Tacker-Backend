using BudgetTracker.Domain.Households;

namespace BudgetTracker.Application.Households;

/// <summary>A household as the caller sees it: settings plus the caller's own role (the frontend's <c>Household</c>).</summary>
public sealed record HouseholdResponse(
    Guid Id,
    string Name,
    bool IsPersonal,
    string Currency,
    int PeriodStartDay,
    string TimeZone,
    string Role,
    PermissionsResponse Permissions)
{
    public static HouseholdResponse For(Household household, Guid actor)
    {
        var role = household.ActiveMember(actor)?.Role ?? HouseholdRole.Contributor;
        var s = household.Settings;
        var p = s.Permissions;
        return new HouseholdResponse(
            household.Id,
            s.Name,
            household.IsPersonal,
            s.Currency,
            s.PeriodStartDay,
            s.TimeZone,
            role == HouseholdRole.Admin ? "admin" : "contributor",
            new PermissionsResponse(
                p.ContributorsCanEditOthers,
                p.ContributorsCanDeleteOthers,
                p.ContributorsCanManageCategories,
                p.ContributorsCanInvite));
    }
}

public sealed record PermissionsResponse(
    bool ContributorsCanEditOthers,
    bool ContributorsCanDeleteOthers,
    bool ContributorsCanManageCategories,
    bool ContributorsCanInvite)
{
    public Permissions ToDomain() => new(
        ContributorsCanEditOthers,
        ContributorsCanDeleteOthers,
        ContributorsCanManageCategories,
        ContributorsCanInvite);
}
