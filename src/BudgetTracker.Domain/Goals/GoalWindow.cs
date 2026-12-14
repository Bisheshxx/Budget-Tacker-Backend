namespace BudgetTracker.Domain.Goals;

/// <summary>
/// The span a Goal covers, half-open <c>[Start, End)</c>, built from Periods (CONTEXT.md, "Goal Window"): monthly is
/// the Period containing today; half-yearly is six Periods starting with the one containing 1 January or 1 July;
/// yearly is twelve Periods starting with the one containing 1 January. So every window nests inside the larger ones.
/// </summary>
public readonly record struct GoalWindow(DateOnly Start, DateOnly End)
{
    public bool Contains(DateOnly date) => Start <= date && date < End;

    /// <summary>The window of <paramref name="cadence"/> that contains <paramref name="today"/>.</summary>
    public static GoalWindow For(GoalCadence cadence, DateOnly today, int periodStartDay)
    {
        var day = Math.Clamp(periodStartDay, 1, 28);
        return cadence switch
        {
            GoalCadence.Monthly => Spanning(PeriodStart(today, day), 1),
            GoalCadence.HalfYearly => Latest(today, day, months: 6, [new(today.Year, 1, 1), new(today.Year, 7, 1), new(today.Year + 1, 1, 1)]),
            GoalCadence.Yearly => Latest(today, day, months: 12, [new(today.Year, 1, 1), new(today.Year + 1, 1, 1)]),
            _ => throw new ArgumentOutOfRangeException(nameof(cadence), cadence, null),
        };
    }

    /// <summary>
    /// Starts at the Period containing the latest anchor date whose Period has already begun. Anchors are in
    /// ascending order, and the Period containing the first one (1 January of this year) always starts on or before today.
    /// </summary>
    private static GoalWindow Latest(DateOnly today, int day, int months, DateOnly[] anchors)
    {
        var start = anchors.Select(a => PeriodStart(a, day)).Last(s => s <= today);
        return Spanning(start, months);
    }

    private static GoalWindow Spanning(DateOnly start, int months) => new(start, start.AddMonths(months));

    /// <summary>The start of the Period containing <paramref name="date"/> (the frontend's <c>resolvePeriod</c>).</summary>
    private static DateOnly PeriodStart(DateOnly date, int day)
    {
        var thisMonth = new DateOnly(date.Year, date.Month, day);
        return date.Day >= day ? thisMonth : thisMonth.AddMonths(-1);
    }
}
