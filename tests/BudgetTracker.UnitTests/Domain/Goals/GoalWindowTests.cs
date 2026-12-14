using BudgetTracker.Domain.Goals;
using Xunit;

namespace BudgetTracker.UnitTests.Domain.Goals;

/// <summary>
/// Goal Windows are built from Periods (CONTEXT.md): monthly = the Period, half-yearly = six Periods from the one
/// containing 1 Jan or 1 Jul, yearly = twelve from the one containing 1 Jan. Ranges are half-open.
/// </summary>
public class GoalWindowTests
{
    private static DateOnly D(string ymd) => DateOnly.ParseExact(ymd, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private static (string Start, string End) Window(GoalCadence cadence, string today, int startDay)
    {
        var window = GoalWindow.For(cadence, D(today), startDay);
        return (window.Start.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), window.End.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
    }

    // ---- the Period (same rule as the frontend's resolvePeriod) ---------------

    [Theory]
    [InlineData("2026-12-10", 1, "2026-12-01", "2027-01-01")]
    [InlineData("2026-12-10", 25, "2026-11-25", "2026-12-25")]
    [InlineData("2026-12-25", 25, "2026-12-25", "2027-01-25")]
    [InlineData("2026-12-24", 25, "2026-11-25", "2026-12-25")]
    [InlineData("2027-01-05", 25, "2026-12-25", "2027-01-25")]
    [InlineData("2026-03-01", 28, "2026-02-28", "2026-03-28")]
    public void Monthly_is_the_period_containing_today(string today, int day, string start, string end) =>
        Assert.Equal((start, end), Window(GoalCadence.Monthly, today, day));

    // ---- half-yearly ----------------------------------------------------------

    [Theory]
    [InlineData("2026-03-15", 1, "2026-01-01", "2026-07-01")]
    [InlineData("2026-06-30", 1, "2026-01-01", "2026-07-01")]
    [InlineData("2026-07-01", 1, "2026-07-01", "2027-01-01")]
    [InlineData("2026-12-31", 1, "2026-07-01", "2027-01-01")]
    // Start day 25: the Period containing 1 Jan starts 25 Dec, the one containing 1 Jul starts 25 Jun.
    [InlineData("2026-03-15", 25, "2025-12-25", "2026-06-25")]
    [InlineData("2026-06-24", 25, "2025-12-25", "2026-06-25")]
    [InlineData("2026-06-25", 25, "2026-06-25", "2026-12-25")]
    [InlineData("2026-12-24", 25, "2026-06-25", "2026-12-25")]
    [InlineData("2026-12-25", 25, "2026-12-25", "2027-06-25")]
    [InlineData("2026-12-31", 25, "2026-12-25", "2027-06-25")]
    public void Half_yearly_is_six_periods_from_the_one_containing_1_january_or_1_july(string today, int day, string start, string end) =>
        Assert.Equal((start, end), Window(GoalCadence.HalfYearly, today, day));

    // ---- yearly ---------------------------------------------------------------

    [Theory]
    [InlineData("2026-01-01", 1, "2026-01-01", "2027-01-01")]
    [InlineData("2026-12-31", 1, "2026-01-01", "2027-01-01")]
    [InlineData("2026-12-10", 25, "2025-12-25", "2026-12-25")]
    [InlineData("2026-12-24", 25, "2025-12-25", "2026-12-25")]
    [InlineData("2026-12-25", 25, "2026-12-25", "2027-12-25")]
    [InlineData("2027-01-01", 25, "2026-12-25", "2027-12-25")]
    [InlineData("2026-12-31", 28, "2026-12-28", "2027-12-28")]
    public void Yearly_is_twelve_periods_from_the_one_containing_1_january(string today, int day, string start, string end) =>
        Assert.Equal((start, end), Window(GoalCadence.Yearly, today, day));

    [Theory]
    [InlineData(1)]
    [InlineData(15)]
    [InlineData(25)]
    [InlineData(28)]
    public void Every_window_nests_inside_the_larger_ones_all_year(int day)
    {
        for (var today = D("2026-01-01"); today < D("2028-01-01"); today = today.AddDays(1))
        {
            var month = GoalWindow.For(GoalCadence.Monthly, today, day);
            var half = GoalWindow.For(GoalCadence.HalfYearly, today, day);
            var year = GoalWindow.For(GoalCadence.Yearly, today, day);

            Assert.True(month.Contains(today) && half.Contains(today) && year.Contains(today), $"{today} with day {day}");
            Assert.True(half.Start <= month.Start && month.End <= half.End, $"month in half on {today}");
            Assert.True(year.Start <= half.Start && half.End <= year.End, $"half in year on {today}");
        }
    }
}
