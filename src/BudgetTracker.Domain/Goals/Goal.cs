using BudgetTracker.Domain.SharedKernel;

namespace BudgetTracker.Domain.Goals;

/// <summary>
/// A user's promise to keep their Personal household's spending under <see cref="LimitCents"/> for one Goal Window,
/// with a Reward to buy if it leaves room (CONTEXT.md, ADR 0015). It belongs to the user, never to a group. Its
/// window is fixed at creation. Whether it is met is computed from the current entries, never stored. The terms can
/// change at any time: sticking to it is up to the user.
/// </summary>
public sealed class Goal : AggregateRoot<Guid>
{
    public const int MaxRewardNameLength = 80;

    private Goal()
    {
    }

    private Goal(Guid id, Guid userId, GoalCadence cadence, GoalWindow window, DateTimeOffset now)
        : base(id)
    {
        UserId = userId;
        Cadence = cadence;
        WindowStart = window.Start;
        WindowEnd = window.End;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public Guid UserId { get; private set; }

    public GoalCadence Cadence { get; private set; }

    public DateOnly WindowStart { get; private set; }

    /// <summary>Exclusive.</summary>
    public DateOnly WindowEnd { get; private set; }

    public GoalWindow Window => new(WindowStart, WindowEnd);

    public int LimitCents { get; private set; }

    public string RewardName { get; private set; } = string.Empty;

    public int RewardCents { get; private set; }

    /// <summary>When the user dismissed the congratulation dialog. It only stops the dialog showing again.</summary>
    public DateTimeOffset? CelebratedAt { get; private set; }

    /// <summary>When the congratulation email was sent (or claimed for sending).</summary>
    public DateTimeOffset? NotifiedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>The caller validates the amounts (limit &gt; 0, 0 &lt;= reward &lt; limit) and the name.</summary>
    public static Goal Create(
        Guid id,
        Guid userId,
        GoalCadence cadence,
        GoalWindow window,
        int limitCents,
        string rewardName,
        int rewardCents,
        DateTimeOffset now)
    {
        var goal = new Goal(id, userId, cadence, window, now);
        goal.SetTerms(limitCents, rewardName, rewardCents);
        return goal;
    }

    /// <summary>Changes the terms, never the cadence or window. Doesn't clear the celebrated or notified stamps.</summary>
    public void Update(int limitCents, string rewardName, int rewardCents, DateTimeOffset now)
    {
        SetTerms(limitCents, rewardName, rewardCents);
        UpdatedAt = now;
    }

    /// <summary>Met when spending leaves at least the Reward amount under the limit.</summary>
    public bool IsMet(long spentCents) => spentCents <= (long)LimitCents - RewardCents;

    public GoalStatus StatusOn(DateOnly today, long spentCents) =>
        today < WindowEnd ? GoalStatus.Active
        : IsMet(spentCents) ? GoalStatus.Met
        : GoalStatus.Missed;

    public void MarkCelebrated(DateTimeOffset now) => CelebratedAt ??= now;

    private void SetTerms(int limitCents, string rewardName, int rewardCents)
    {
        LimitCents = limitCents;
        RewardName = rewardName.Trim();
        RewardCents = rewardCents;
    }
}
