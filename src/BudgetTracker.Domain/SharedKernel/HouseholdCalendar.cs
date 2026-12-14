namespace BudgetTracker.Domain.SharedKernel;

/// <summary>The one place a moment becomes a date: "today" is the calendar day in the household's IANA zone.</summary>
public static class HouseholdCalendar
{
    /// <summary>Today in <paramref name="timeZone"/>; an unknown or missing zone falls back to UTC.</summary>
    public static DateOnly Today(DateTimeOffset now, string? timeZone)
    {
        var zone = !string.IsNullOrWhiteSpace(timeZone) && TimeZoneInfo.TryFindSystemTimeZoneById(timeZone, out var found)
            ? found
            : TimeZoneInfo.Utc;
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
    }
}
