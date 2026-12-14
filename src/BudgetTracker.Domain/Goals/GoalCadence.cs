namespace BudgetTracker.Domain.Goals;

/// <summary>How long a Goal Window lasts. There is no weekly cadence (ADR 0015): ISO weeks don't line up with Periods.</summary>
public enum GoalCadence
{
    Monthly,
    HalfYearly,
    Yearly,
}
