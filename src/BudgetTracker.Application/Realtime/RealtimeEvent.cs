using BudgetTracker.Application.Abstractions;

namespace BudgetTracker.Application.Realtime;

/// <summary>One event on the realtime stream. <c>Change</c> is set only for <see cref="Changed"/>.</summary>
public sealed record RealtimeEvent(string Type, HouseholdChanged? Change)
{
    /// <summary>First event: the subscription is live, nothing published after it is missed.</summary>
    public const string Ready = "ready";

    /// <summary><c>{ householdId, resources[] }</c>: refetch those resources. A hint, never data.</summary>
    public const string Changed = "household.changed";

    /// <summary>Keeps proxies from closing an idle stream.</summary>
    public const string Heartbeat = "heartbeat";
}
