namespace BudgetTracker.Domain.Households;

/// <summary>The settings an Admin can change. Currency, Period day and zone belong to the household, not the user.</summary>
public sealed record HouseholdSettings(
    string Name,
    string Currency,
    int PeriodStartDay,
    string TimeZone,
    Permissions Permissions)
{
    // EF Core materializes the nested Permissions separately, so it needs a constructor it can call.
    private HouseholdSettings()
        : this(string.Empty, string.Empty, 1, string.Empty, Permissions.Defaults)
    {
    }
}
