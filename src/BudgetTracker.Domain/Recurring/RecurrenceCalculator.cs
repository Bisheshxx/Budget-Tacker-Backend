namespace BudgetTracker.Domain.Recurring;

/// <summary>
/// Pure occurrence-date math, a faithful port of the frontend's <c>src/features/recurring/due.ts</c> and
/// <c>nthWeekdayOfMonth</c> in <c>src/shared/lib/period.ts</c>. No I/O, no clock: "today" is passed in.
/// </summary>
public static class RecurrenceCalculator
{
    /// <summary>The nth <paramref name="weekday"/> of a month, or the last one when <paramref name="nth"/> is -1.</summary>
    public static DateOnly NthWeekdayOfMonth(int year, int month, DayOfWeek weekday, int nth)
    {
        if (nth == -1)
        {
            var lastDay = DateTime.DaysInMonth(year, month);
            var lastDow = (int)new DateOnly(year, month, lastDay).DayOfWeek;
            return new DateOnly(year, month, lastDay - ((lastDow - (int)weekday + 7) % 7));
        }

        var firstDow = (int)new DateOnly(year, month, 1).DayOfWeek;
        var first = 1 + (((int)weekday - firstDow + 7) % 7);
        return new DateOnly(year, month, first + ((nth - 1) * 7));
    }

    /// <summary>
    /// Occurrence dates from <paramref name="windowStart"/> (clamped to the first due date) up to and including
    /// <paramref name="today"/>.
    /// </summary>
    public static IReadOnlyList<DateOnly> OccurrencesThrough(RecurrenceSchedule schedule, DateOnly windowStart, DateOnly today)
    {
        var start = Max(schedule.FirstDueDate, windowStart);
        var dates = new List<DateOnly>();

        if (schedule.Frequency == RecurringFrequency.Monthly)
        {
            var rule = RuleFor(schedule);
            var date = NextMonthlyOnOrAfter(schedule.FirstDueDate, rule, start);
            var (year, month) = (date.Year, date.Month);
            while (date <= today)
            {
                dates.Add(date);
                (year, month) = AddMonth(year, month);
                date = DateFor(rule, year, month);
            }

            return dates;
        }

        var interval = IntervalDays(schedule.Frequency);
        for (var date = NextIntervalOnOrAfter(schedule.FirstDueDate, start, interval); date <= today; date = date.AddDays(interval))
        {
            if (date >= windowStart)
            {
                dates.Add(date);
            }
        }

        return dates;
    }

    /// <summary>The single next occurrence on or after <paramref name="from"/>, not bounded by today.</summary>
    public static DateOnly NextOnOrAfter(RecurrenceSchedule schedule, DateOnly from)
    {
        var start = Max(schedule.FirstDueDate, from);
        return schedule.Frequency == RecurringFrequency.Monthly
            ? NextMonthlyOnOrAfter(schedule.FirstDueDate, RuleFor(schedule), start)
            : NextIntervalOnOrAfter(schedule.FirstDueDate, start, IntervalDays(schedule.Frequency));
    }

    /// <summary>True when <paramref name="date"/> is one of the schedule's occurrence dates.</summary>
    public static bool IsOccurrence(RecurrenceSchedule schedule, DateOnly date) =>
        date >= schedule.FirstDueDate && NextOnOrAfter(schedule, date) == date;

    /// <summary>
    /// The first due date for an nth-weekday rule: this month's date, or next month's if it has already passed.
    /// The server always derives it; a client's value is never trusted.
    /// </summary>
    public static DateOnly DeriveNthWeekdayFirstDueDate(MonthlyRule.NthWeekday rule, DateOnly today)
    {
        var thisMonth = NthWeekdayOfMonth(today.Year, today.Month, rule.Weekday, rule.Nth);
        if (thisMonth >= today)
        {
            return thisMonth;
        }

        var (year, month) = AddMonth(today.Year, today.Month);
        return NthWeekdayOfMonth(year, month, rule.Weekday, rule.Nth);
    }

    // A monthly template with a missing rule falls back to its first due date's day (defensive, mirrors due.ts).
    private static MonthlyRule RuleFor(RecurrenceSchedule schedule) =>
        schedule.Rule ?? new MonthlyRule.DayOfMonth(schedule.FirstDueDate.Day);

    private static DateOnly DateFor(MonthlyRule rule, int year, int month) => rule switch
    {
        MonthlyRule.NthWeekday n => NthWeekdayOfMonth(year, month, n.Weekday, n.Nth),
        MonthlyRule.DayOfMonth d => new DateOnly(year, month, d.Day),
        _ => throw new InvalidOperationException("Unknown monthly rule."),
    };

    private static DateOnly NextMonthlyOnOrAfter(DateOnly firstDueDate, MonthlyRule rule, DateOnly from)
    {
        var (year, month) = (firstDueDate.Year, firstDueDate.Month);
        var date = DateFor(rule, year, month);
        while (date < from)
        {
            (year, month) = AddMonth(year, month);
            date = DateFor(rule, year, month);
        }

        return date;
    }

    private static DateOnly NextIntervalOnOrAfter(DateOnly firstDueDate, DateOnly from, int intervalDays)
    {
        var startOffset = Math.Max(0, from.DayNumber - firstDueDate.DayNumber);
        var firstOffset = (int)Math.Ceiling(startOffset / (double)intervalDays) * intervalDays;
        return firstDueDate.AddDays(firstOffset);
    }

    private static int IntervalDays(RecurringFrequency frequency) => frequency == RecurringFrequency.Weekly ? 7 : 14;

    private static (int Year, int Month) AddMonth(int year, int month) => month == 12 ? (year + 1, 1) : (year, month + 1);

    private static DateOnly Max(DateOnly a, DateOnly b) => a > b ? a : b;
}
