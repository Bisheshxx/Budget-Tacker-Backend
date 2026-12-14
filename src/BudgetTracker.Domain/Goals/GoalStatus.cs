namespace BudgetTracker.Domain.Goals;

/// <summary>Always computed from the current entries, never stored (ADR 0015).</summary>
public enum GoalStatus
{
    /// <summary>The window hasn't ended yet.</summary>
    Active,

    /// <summary>The window has ended and spending left at least the Reward amount under the limit.</summary>
    Met,

    /// <summary>The window has ended and spending did not leave room for the Reward.</summary>
    Missed,
}
