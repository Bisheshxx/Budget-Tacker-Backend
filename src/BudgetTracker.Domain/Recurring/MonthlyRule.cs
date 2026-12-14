namespace BudgetTracker.Domain.Recurring;

public enum RecurringKind
{
    Expense,
    Income,
}

public enum RecurringFrequency
{
    Weekly,
    Fortnightly,
    Monthly,
}

public enum OccurrenceStatus
{
    Confirmed,
    Skipped,
}

/// <summary>How a monthly template picks its day: a fixed day (1..28) or the nth weekday (nth 1..4, or -1 for last).</summary>
public abstract record MonthlyRule
{
    public const string DayOfMonthType = "day-of-month";
    public const string NthWeekdayType = "nth-weekday";

    public sealed record DayOfMonth(int Day) : MonthlyRule;

    /// <summary><paramref name="Weekday"/> uses .NET's numbering, Sunday = 0, which matches the frontend.</summary>
    public sealed record NthWeekday(DayOfWeek Weekday, int Nth) : MonthlyRule;

    public bool IsValid => this switch
    {
        DayOfMonth d => d.Day is >= 1 and <= 28,
        NthWeekday n => n.Nth is >= 1 and <= 4 or -1 && Enum.IsDefined(n.Weekday),
        _ => false,
    };
}

/// <summary>The part of a template that decides its dates.</summary>
public sealed record RecurrenceSchedule(RecurringFrequency Frequency, MonthlyRule? Rule, DateOnly FirstDueDate);
