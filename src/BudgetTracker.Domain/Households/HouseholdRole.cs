namespace BudgetTracker.Domain.Households;

public enum HouseholdRole
{
    Admin,
    Contributor,
}

/// <summary>What happened when a member left: they left, or they were the last one and the household goes with them.</summary>
public enum LeaveOutcome
{
    Left,
    HouseholdDeleted,
}
