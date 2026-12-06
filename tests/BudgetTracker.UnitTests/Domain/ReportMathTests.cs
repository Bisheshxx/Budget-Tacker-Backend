using BudgetTracker.Domain.Reports;
using BudgetTracker.Domain.Transactions;
using Xunit;

namespace BudgetTracker.UnitTests.Domain;

/// <summary>Port of the frontend's <c>tests/shared/services/report-compute.util.test.ts</c>, case for case.</summary>
public class ReportMathTests
{
    private static readonly Guid Food = Guid.Parse("00000000-0000-0000-0000-0000000000f0");
    private static readonly Guid New = Guid.Parse("00000000-0000-0000-0000-0000000000e1");
    private static readonly Guid Gone = Guid.Parse("00000000-0000-0000-0000-0000000000e2");
    private static readonly Guid Small = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid Big = Guid.Parse("00000000-0000-0000-0000-0000000000a2");

    private static ReportEntry Tx(TransactionType type = TransactionType.Expense, long amount = 0, Guid? category = null, string date = "2026-06-01") =>
        new(category, type, amount, DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture));

    private static DateOnly D(string date) => DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture);

    // ---- percentChange ----

    [Fact]
    public void Percent_change_is_the_signed_fraction_off_the_previous_base()
    {
        Assert.Equal(0.18, ReportMath.PercentChange(118, 100)!.Value, 10);
        Assert.Equal(-0.2, ReportMath.PercentChange(80, 100)!.Value, 10);
    }

    [Fact]
    public void Percent_change_is_null_off_a_zero_base() => Assert.Null(ReportMath.PercentChange(500, 0));

    [Fact]
    public void Percent_change_is_null_when_both_are_zero() => Assert.Null(ReportMath.PercentChange(0, 0));

    [Fact]
    public void Percent_change_is_minus_one_when_current_dropped_to_zero() => Assert.Equal(-1, ReportMath.PercentChange(0, 100));

    // ---- computeComparison ----

    [Fact]
    public void Comparison_reports_income_expenses_and_net()
    {
        var result = ReportMath.Compare(
            [Tx(TransactionType.Income, 2000), Tx(amount: 1180, category: Food)],
            [Tx(TransactionType.Income, 2000), Tx(amount: 1000, category: Food)]);

        Assert.Equal(1180, result.Expenses.CurrentCents);
        Assert.Equal(1000, result.Expenses.PreviousCents);
        Assert.Equal(180, result.Expenses.DeltaCents);
        Assert.Equal(0.18, result.Expenses.DeltaPercent!.Value, 10);
        Assert.Equal(0, result.Income.DeltaCents);
        Assert.Equal(0, result.Income.DeltaPercent);
        Assert.Equal(820, result.Net.CurrentCents);
        Assert.Equal(1000, result.Net.PreviousCents);
        Assert.Equal(-180, result.Net.DeltaCents);
    }

    [Fact]
    public void Comparison_covers_the_union_of_categories()
    {
        var result = ReportMath.Compare(
            [Tx(amount: 1180, category: Food), Tx(amount: 500, category: New)],
            [Tx(amount: 1000, category: Food), Tx(amount: 300, category: Gone)]);
        var byId = result.ByCategory.ToDictionary(c => c.CategoryId!.Value);

        Assert.Equal(new CategoryDelta(Food, 1180, 1000, 180, byId[Food].DeltaPercent), byId[Food]);
        Assert.Equal(new CategoryDelta(New, 500, 0, 500, null), byId[New]);
        Assert.Equal(new CategoryDelta(Gone, 0, 300, -300, -1), byId[Gone]);
    }

    [Fact]
    public void Comparison_sorts_categories_by_absolute_change_largest_first()
    {
        var result = ReportMath.Compare(
            [Tx(amount: 100, category: Small), Tx(amount: 900, category: Big)],
            [Tx(amount: 50, category: Small)]);

        Assert.Equal([Big, Small], result.ByCategory.Select(c => c.CategoryId!.Value).ToList());
    }

    [Fact]
    public void Comparison_excludes_income_from_categories() =>
        Assert.Empty(ReportMath.Compare([Tx(TransactionType.Income, 5000)], []).ByCategory);

    [Fact]
    public void Comparison_handles_an_empty_previous_range()
    {
        var result = ReportMath.Compare([Tx(amount: 500, category: Food)], []);
        Assert.Null(result.Expenses.DeltaPercent);
        Assert.Equal(500, result.Expenses.DeltaCents);
    }

    [Fact]
    public void Uncategorized_is_its_own_bucket()
    {
        var rollup = ReportMath.Roll([Tx(amount: 100), Tx(amount: 50, category: Food), Tx(amount: 200)]);
        Assert.Equal([new CategorySpend(null, 300), new CategorySpend(Food, 50)], rollup.ByCategory);
    }

    // ---- computeWeeks ----

    [Fact]
    public void Weeks_slice_the_range_and_clamp_the_last_one()
    {
        var weeks = ReportMath.Weeks([], D("2026-06-01"), D("2026-07-01"));

        Assert.Equal(5, weeks.Count);
        Assert.Equal((D("2026-06-01"), D("2026-06-08")), (weeks[0].WeekStart, weeks[0].WeekEnd));
        Assert.Equal((D("2026-06-22"), D("2026-06-29")), (weeks[3].WeekStart, weeks[3].WeekEnd));
        Assert.Equal((D("2026-06-29"), D("2026-07-01")), (weeks[4].WeekStart, weeks[4].WeekEnd));
    }

    [Fact]
    public void Weeks_bucket_by_day_offset()
    {
        var weeks = ReportMath.Weeks(
            [
                Tx(amount: 100, date: "2026-06-01"),
                Tx(amount: 200, date: "2026-06-07"),
                Tx(amount: 400, date: "2026-06-08"),
                Tx(TransactionType.Income, 999, date: "2026-06-30"),
            ],
            D("2026-06-01"),
            D("2026-07-01"));

        Assert.Equal(300, weeks[0].ExpensesCents);
        Assert.Equal(400, weeks[1].ExpensesCents);
        Assert.Equal(999, weeks[4].IncomeCents);
    }

    [Fact]
    public void Weeks_ignore_dates_outside_the_range() =>
        Assert.Equal(0, ReportMath.Weeks([Tx(amount: 100, date: "2026-07-15")], D("2026-06-01"), D("2026-07-01")).Sum(w => w.ExpensesCents));

    [Fact]
    public void Compute_assembles_the_report()
    {
        var report = ReportMath.Compute(
            [Tx(amount: 100, category: Food, date: "2026-06-02"), Tx(TransactionType.Income, 500, date: "2026-06-03")],
            [Tx(amount: 50, category: Food, date: "2026-05-02")],
            D("2026-06-01"),
            D("2026-07-01"));

        Assert.Equal([new CategorySpend(Food, 100)], report.CurrentByCategory);
        Assert.Equal(5, report.Weeks.Count);
        Assert.Equal(50, report.Comparison.Expenses.DeltaCents);
    }
}
