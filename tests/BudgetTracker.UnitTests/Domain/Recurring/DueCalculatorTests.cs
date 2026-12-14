using BudgetTracker.Domain.Recurring;
using Xunit;

namespace BudgetTracker.UnitTests.Domain.Recurring;

/// <summary>
/// Port of the frontend's <c>tests/features/recurring/due.test.ts</c>, case for case. June 2026 starts on a
/// Monday, so Mondays fall on the 1st, 8th, 15th, 22nd and 29th; Fridays on the 5th, 12th, 19th and 26th.
/// </summary>
public class DueCalculatorTests
{
    private static readonly DateOnly PeriodStart = D("2026-06-01");
    private static readonly Guid Re1 = Guid.NewGuid();

    private static DateOnly D(string ymd) => DateOnly.ParseExact(ymd, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private static DueTemplate Template(
        RecurringFrequency frequency = RecurringFrequency.Monthly,
        MonthlyRule? rule = null,
        string firstDueDate = "2026-06-05",
        bool active = true,
        string name = "Rent",
        Guid? id = null) =>
        new(id ?? Re1, name, active, new RecurrenceSchedule(
            frequency,
            frequency == RecurringFrequency.Monthly ? rule ?? new MonthlyRule.DayOfMonth(5) : null,
            D(firstDueDate)));

    private static string[] Dates(IEnumerable<DueOccurrence> due) =>
        due.Select(d => d.OccurrenceDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)).ToArray();

    private static IReadOnlyList<DueOccurrence> Due(DueTemplate template, string start, string today, params (Guid, string)[] resolved) =>
        DueCalculator.Compute([template], D(start), D(today), resolved.Select(r => (r.Item1, D(r.Item2))));

    // ---- monthly (day-of-month) ---------------------------------------------

    [Fact]
    public void Monthly_surfaces_once_per_month_on_the_first_due_date_day_when_it_has_passed()
    {
        var template = Template();
        var due = Due(template, "2026-06-01", "2026-06-20");

        var single = Assert.Single(due);
        Assert.Equal(template, single.Template);
        Assert.Equal(D("2026-06-05"), single.OccurrenceDate);
    }

    [Fact]
    public void Monthly_does_not_surface_before_its_anchor_date_in_the_period() =>
        Assert.Empty(Due(Template(), "2026-06-01", "2026-06-03"));

    [Fact]
    public void Monthly_continues_from_the_first_due_date_day_across_window_boundaries() =>
        Assert.Equal(["2026-07-05"], Dates(Due(Template(), "2026-06-15", "2026-07-10")));

    [Fact]
    public void Monthly_excludes_an_occurrence_already_confirmed_or_skipped() =>
        Assert.Empty(Due(Template(), "2026-06-01", "2026-06-20", (Re1, "2026-06-05")));

    // ---- monthly (nth-weekday) ----------------------------------------------

    [Fact]
    public void Nth_weekday_surfaces_on_the_2nd_Tuesday_of_the_month()
    {
        var template = Template(rule: new MonthlyRule.NthWeekday(DayOfWeek.Tuesday, 2), firstDueDate: "2026-06-09");
        Assert.Equal(["2026-06-09"], Dates(Due(template, "2026-06-01", "2026-06-20")));
    }

    [Fact]
    public void Nth_weekday_surfaces_on_the_last_Friday_of_a_4_Friday_month()
    {
        var template = Template(rule: new MonthlyRule.NthWeekday(DayOfWeek.Friday, -1), firstDueDate: "2026-06-26");
        Assert.Equal(["2026-06-26"], Dates(Due(template, "2026-06-01", "2026-06-30")));
    }

    [Fact]
    public void Nth_weekday_surfaces_on_the_last_Friday_of_a_5_Friday_month()
    {
        var template = Template(rule: new MonthlyRule.NthWeekday(DayOfWeek.Friday, -1), firstDueDate: "2026-07-31");
        Assert.Equal(["2026-07-31"], Dates(Due(template, "2026-07-01", "2026-07-31")));
    }

    [Fact]
    public void Nth_weekday_continues_across_month_boundaries()
    {
        var template = Template(rule: new MonthlyRule.NthWeekday(DayOfWeek.Tuesday, 2), firstDueDate: "2026-06-09");
        Assert.Equal(["2026-07-14"], Dates(Due(template, "2026-06-15", "2026-07-14")));
    }

    // ---- weekly / fortnightly -----------------------------------------------

    [Fact]
    public void Weekly_surfaces_every_7_days_from_the_first_due_date_up_to_today() =>
        Assert.Equal(
            ["2026-06-01", "2026-06-08", "2026-06-15"],
            Dates(Due(Template(RecurringFrequency.Weekly, firstDueDate: "2026-06-01"), "2026-06-01", "2026-06-20")));

    [Fact]
    public void Weekly_does_not_surface_dates_later_than_today() =>
        Assert.Equal(
            ["2026-06-01", "2026-06-08"],
            Dates(Due(Template(RecurringFrequency.Weekly, firstDueDate: "2026-06-01"), "2026-06-01", "2026-06-10")));

    [Fact]
    public void Weekly_excludes_an_occurrence_already_resolved() =>
        Assert.Equal(
            ["2026-06-01", "2026-06-15"],
            Dates(Due(Template(RecurringFrequency.Weekly, firstDueDate: "2026-06-01"), "2026-06-01", "2026-06-20", (Re1, "2026-06-08"))));

    [Fact]
    public void Fortnightly_surfaces_every_14_days_from_the_first_due_date() =>
        Assert.Equal(
            ["2026-06-01", "2026-06-15", "2026-06-29"],
            Dates(Due(Template(RecurringFrequency.Fortnightly, firstDueDate: "2026-06-01"), "2026-06-01", "2026-06-30")));

    [Fact]
    public void Never_surfaces_an_inactive_template() =>
        Assert.Empty(Due(Template(active: false), "2026-06-01", "2026-06-20"));

    [Fact]
    public void Sorts_due_items_by_date_then_template_name()
    {
        var monthly = Template(name: "Rent", id: Guid.NewGuid());
        var weekly = Template(RecurringFrequency.Weekly, firstDueDate: "2026-06-01", name: "Gym", id: Guid.NewGuid());

        var due = DueCalculator.Compute([monthly, weekly], PeriodStart, D("2026-06-15"), []);

        Assert.Equal(["2026-06-01", "2026-06-05", "2026-06-08", "2026-06-15"], Dates(due));
    }

    [Fact]
    public void Same_date_sorts_by_name()
    {
        var rent = Template(name: "Rent", id: Guid.NewGuid());
        var gym = Template(name: "Gym", id: Guid.NewGuid());

        var due = DueCalculator.Compute([rent, gym], PeriodStart, D("2026-06-05"), []);

        Assert.Equal(["Gym", "Rent"], due.Select(d => d.Template.Name));
    }

    // ---- next occurrence on/after -------------------------------------------

    [Fact]
    public void Next_returns_the_next_weekly_date_on_or_after_from() =>
        Assert.Equal(
            D("2026-06-15"),
            RecurrenceCalculator.NextOnOrAfter(Template(RecurringFrequency.Weekly, firstDueDate: "2026-06-01").Schedule, D("2026-06-10")));

    [Fact]
    public void Next_returns_a_future_date_beyond_today() =>
        Assert.Equal(D("2026-07-05"), RecurrenceCalculator.NextOnOrAfter(Template().Schedule, D("2026-06-06")));

    [Fact]
    public void Next_resolves_an_nth_weekday_rule() =>
        Assert.Equal(
            D("2026-07-31"),
            RecurrenceCalculator.NextOnOrAfter(
                Template(rule: new MonthlyRule.NthWeekday(DayOfWeek.Friday, -1), firstDueDate: "2026-06-26").Schedule,
                D("2026-06-27")));

    // ---- extra cases the handoff asks for (section 10.7) --------------------

    [Theory]
    [InlineData(2026, 1, "2026-01-30")]
    [InlineData(2026, 2, "2026-02-27")]
    [InlineData(2026, 5, "2026-05-29")]
    [InlineData(2026, 7, "2026-07-31")]
    [InlineData(2028, 2, "2028-02-25")]
    public void Last_Friday_across_months(int year, int month, string expected) =>
        Assert.Equal(D(expected), RecurrenceCalculator.NthWeekdayOfMonth(year, month, DayOfWeek.Friday, -1));

    [Fact]
    public void Last_Tuesday_of_a_leap_year_February_is_the_29th() =>
        Assert.Equal(D("2028-02-29"), RecurrenceCalculator.NthWeekdayOfMonth(2028, 2, DayOfWeek.Tuesday, -1));

    [Fact]
    public void Catch_up_is_unbounded_from_an_old_first_due_date()
    {
        var template = Template(firstDueDate: "2026-01-05");
        Assert.Equal(6, Due(template, "2026-01-05", "2026-06-20").Count);
    }

    [Theory]
    [InlineData("2026-06-29", true)]
    [InlineData("2026-06-30", false)]
    [InlineData("2026-05-25", false)]
    public void Is_occurrence_checks_the_schedule(string date, bool expected) =>
        Assert.Equal(expected, RecurrenceCalculator.IsOccurrence(Template(RecurringFrequency.Weekly, firstDueDate: "2026-06-01").Schedule, D(date)));

    [Theory]
    [InlineData("2026-06-01", "2026-06-09")]
    [InlineData("2026-06-09", "2026-06-09")]
    [InlineData("2026-06-10", "2026-07-14")]
    [InlineData("2026-12-20", "2027-01-12")]
    public void Nth_weekday_first_due_date_rolls_to_next_month_once_passed(string today, string expected) =>
        Assert.Equal(
            D(expected),
            RecurrenceCalculator.DeriveNthWeekdayFirstDueDate(new MonthlyRule.NthWeekday(DayOfWeek.Tuesday, 2), D(today)));
}
