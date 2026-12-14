using BudgetTracker.Domain.Goals;

namespace BudgetTracker.Application.Goals;

/// <summary>
/// A Goal on the wire (docs/endpoints.md section 16). <c>SpentCents</c> and <c>Status</c> are computed from the
/// Personal household's current entries on every read; <c>Currency</c> is that household's, at read time.
/// </summary>
public sealed record GoalResponse(
    Guid Id,
    GoalCadence Cadence,
    DateOnly WindowStart,
    DateOnly WindowEnd,
    int LimitCents,
    string RewardName,
    int RewardCents,
    string Currency,
    long SpentCents,
    GoalStatus Status,
    DateTimeOffset? CelebratedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    internal static GoalResponse From(Goal goal, long spentCents, PersonalLedger ledger) =>
        new(
            goal.Id,
            goal.Cadence,
            goal.WindowStart,
            goal.WindowEnd,
            goal.LimitCents,
            goal.RewardName,
            goal.RewardCents,
            ledger.Currency,
            spentCents,
            goal.StatusOn(ledger.Today, spentCents),
            goal.CelebratedAt,
            goal.CreatedAt,
            goal.UpdatedAt);
}
