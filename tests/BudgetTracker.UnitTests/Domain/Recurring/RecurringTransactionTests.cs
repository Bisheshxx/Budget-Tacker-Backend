using BudgetTracker.Domain.Recurring;
using BudgetTracker.Domain.SharedKernel;
using BudgetTracker.Domain.Transactions;
using Xunit;

namespace BudgetTracker.UnitTests.Domain.Recurring;

public class RecurringTransactionTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 10, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 6, 10);

    private static TemplateFields Fields(RecurringFrequency frequency, MonthlyRule? rule, string firstDue = "2026-06-05", int amount = 1000) =>
        new(Guid.NewGuid(), " Rent ", amount, RecurringKind.Expense, frequency, rule, DateOnly.Parse(firstDue, System.Globalization.CultureInfo.InvariantCulture));

    [Fact]
    public void Monthly_without_a_rule_is_a_rule_mismatch()
    {
        var result = RecurringTransaction.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Fields(RecurringFrequency.Monthly, null), Today, Now);
        Assert.Equal("recurring.rule-mismatch", result.Error?.Code);
    }

    [Fact]
    public void Weekly_with_a_rule_is_a_rule_mismatch()
    {
        var result = RecurringTransaction.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Fields(RecurringFrequency.Weekly, new MonthlyRule.DayOfMonth(5)), Today, Now);
        Assert.Equal("recurring.rule-mismatch", result.Error?.Code);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(29)]
    public void Day_of_month_outside_1_to_28_is_invalid(int day)
    {
        var result = RecurringTransaction.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Fields(RecurringFrequency.Monthly, new MonthlyRule.DayOfMonth(day)), Today, Now);
        Assert.Equal("validation.failed", result.Error?.Code);
    }

    [Fact]
    public void Nth_weekday_first_due_date_is_derived_not_trusted()
    {
        var result = RecurringTransaction.Create(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Fields(RecurringFrequency.Monthly, new MonthlyRule.NthWeekday(DayOfWeek.Tuesday, 2), firstDue: "2020-01-01"),
            Today, Now);

        Assert.Equal(new DateOnly(2026, 7, 14), result.Value.FirstDueDate);
        Assert.Equal(new MonthlyRule.NthWeekday(DayOfWeek.Tuesday, 2), result.Value.MonthlyRule);
    }

    [Fact]
    public void Create_trims_the_name_and_raises_a_schedule_change()
    {
        var household = Guid.NewGuid();
        var result = RecurringTransaction.Create(Guid.NewGuid(), household, Guid.NewGuid(), Fields(RecurringFrequency.Weekly, null), Today, Now);

        Assert.Equal("Rent", result.Value.Name);
        Assert.Contains(new RecurringScheduleChanged(household), result.Value.DomainEvents);
    }

    [Fact]
    public void Deactivate_is_idempotent_and_keeps_the_first_time()
    {
        var template = RecurringTransaction.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Fields(RecurringFrequency.Weekly, null), Today, Now).Value;

        template.Deactivate(Now);
        template.Deactivate(Now.AddDays(1));

        Assert.False(template.Active);
        Assert.Equal(Now, template.DeactivatedAt);
    }

    [Fact]
    public void Undo_flips_a_confirmed_occurrence_to_skipped_without_a_transaction()
    {
        var occurrence = RecurringOccurrence.SkipAhead(Guid.NewGuid(), Guid.NewGuid(), Today, Now);
        occurrence.MarkUndone();
        Assert.Equal(OccurrenceStatus.Skipped, occurrence.Status);
        Assert.Null(occurrence.TransactionId);
    }

    [Theory]
    [InlineData(null, "Rent", "Rent")]
    [InlineData("  ", "Rent", "Rent")]
    [InlineData("Paid early", "Rent", "Paid early")]
    [InlineData(null, null, null)]
    public void Note_defaults_to_the_template_name(string? note, string? templateName, string? expected) =>
        Assert.Equal(expected, Transaction.NoteFor(note, templateName));

    [Theory]
    [InlineData("Pacific/Auckland", "2026-11-18")]
    [InlineData("America/Los_Angeles", "2026-11-17")]
    [InlineData(null, "2026-11-17")]
    [InlineData("Not/AZone", "2026-11-17")]
    public void Today_comes_from_the_household_zone(string? zone, string expected) =>
        Assert.Equal(
            DateOnly.Parse(expected, System.Globalization.CultureInfo.InvariantCulture),
            HouseholdCalendar.Today(new DateTimeOffset(2026, 11, 17, 23, 0, 0, TimeSpan.Zero), zone));
}
