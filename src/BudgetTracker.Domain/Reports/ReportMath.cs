using BudgetTracker.Domain.Transactions;

namespace BudgetTracker.Domain.Reports;

/// <summary>What the report math reads from a transaction.</summary>
public sealed record ReportEntry(Guid? CategoryId, TransactionType Type, long AmountCents, DateOnly Date);

/// <summary>Expense spend for one category (<c>null</c> = Uncategorized).</summary>
public sealed record CategorySpend(Guid? CategoryId, long AmountCents);

/// <summary>Totals for one set of entries: income, expenses, net, and expense spend by category (most spent first).</summary>
public sealed record Rollup(long IncomeCents, long ExpensesCents, long NetCents, IReadOnlyList<CategorySpend> ByCategory);

/// <summary>One metric across two ranges. <c>DeltaPercent</c> is fractional (0.18 = +18%) and null off a zero base.</summary>
public record Delta(long CurrentCents, long PreviousCents, long DeltaCents, double? DeltaPercent);

public sealed record CategoryDelta(Guid? CategoryId, long CurrentCents, long PreviousCents, long DeltaCents, double? DeltaPercent)
    : Delta(CurrentCents, PreviousCents, DeltaCents, DeltaPercent);

public sealed record PeriodComparison(Delta Income, Delta Expenses, Delta Net, IReadOnlyList<CategoryDelta> ByCategory);

/// <summary>A 7-day slice of the current range: <c>[WeekStart, WeekEnd)</c>; the last one may be shorter.</summary>
public sealed record WeekSlice(DateOnly WeekStart, DateOnly WeekEnd, long IncomeCents, long ExpensesCents);

public sealed record PeriodReport(PeriodComparison Comparison, IReadOnlyList<WeekSlice> Weeks, IReadOnlyList<CategorySpend> CurrentByCategory);

/// <summary>
/// Port of the frontend's <c>report-compute.util.ts</c> and <c>summary.util.ts</c> (<c>rollup</c>). Pure, integer
/// cents. Orderings keep the frontend's stable-sort tie-breaks: first appearance wins among equals.
/// </summary>
public static class ReportMath
{
    private const int DaysPerWeek = 7;

    public static PeriodReport Compute(
        IReadOnlyList<ReportEntry> current,
        IReadOnlyList<ReportEntry> previous,
        DateOnly currentStart,
        DateOnly currentEnd) =>
        new(Compare(current, previous), Weeks(current, currentStart, currentEnd), Roll(current).ByCategory);

    /// <summary>Signed fractional change off <paramref name="previousCents"/>; null when the base is 0.</summary>
    public static double? PercentChange(long currentCents, long previousCents) =>
        previousCents == 0 ? null : (double)(currentCents - previousCents) / previousCents;

    public static Rollup Roll(IEnumerable<ReportEntry> entries)
    {
        long income = 0, expenses = 0;
        var spend = new List<(Guid? Id, long Cents)>();
        var index = new Dictionary<Guid, int>();
        int? uncategorized = null;

        foreach (var entry in entries)
        {
            if (entry.Type == TransactionType.Income)
            {
                income += entry.AmountCents;
                continue;
            }

            expenses += entry.AmountCents;
            int? slot = entry.CategoryId is { } id ? (index.TryGetValue(id, out var i) ? i : null) : uncategorized;
            if (slot is null)
            {
                spend.Add((entry.CategoryId, 0));
                slot = spend.Count - 1;
                if (entry.CategoryId is { } newId)
                {
                    index[newId] = slot.Value;
                }
                else
                {
                    uncategorized = slot;
                }
            }

            spend[slot.Value] = (spend[slot.Value].Id, spend[slot.Value].Cents + entry.AmountCents);
        }

        var byCategory = spend
            .OrderByDescending(s => s.Cents)
            .Select(s => new CategorySpend(s.Id, s.Cents))
            .ToList();
        return new Rollup(income, expenses, income - expenses, byCategory);
    }

    /// <summary>Current vs previous, overall and per expense category over the union of both, largest absolute change first.</summary>
    public static PeriodComparison Compare(IEnumerable<ReportEntry> current, IEnumerable<ReportEntry> previous)
    {
        var cur = Roll(current);
        var prev = Roll(previous);

        var ids = cur.ByCategory.Select(c => c.CategoryId)
            .Concat(prev.ByCategory.Select(c => c.CategoryId))
            .Distinct()
            .ToList();
        long AmountIn(Rollup r, Guid? id) => r.ByCategory.FirstOrDefault(c => c.CategoryId == id)?.AmountCents ?? 0;

        var byCategory = ids
            .Select(id =>
            {
                var (c, p) = (AmountIn(cur, id), AmountIn(prev, id));
                return new CategoryDelta(id, c, p, c - p, PercentChange(c, p));
            })
            .OrderByDescending(d => Math.Abs(d.DeltaCents))
            .ToList();

        return new PeriodComparison(
            DeltaOf(cur.IncomeCents, prev.IncomeCents),
            DeltaOf(cur.ExpensesCents, prev.ExpensesCents),
            DeltaOf(cur.NetCents, prev.NetCents),
            byCategory);
    }

    /// <summary>Consecutive 7-day slices from <paramref name="start"/>, the last clamped at <paramref name="end"/>.</summary>
    public static IReadOnlyList<WeekSlice> Weeks(IEnumerable<ReportEntry> current, DateOnly start, DateOnly end)
    {
        var totalDays = end.DayNumber - start.DayNumber;
        var weekCount = (int)Math.Ceiling(totalDays / (double)DaysPerWeek);
        var income = new long[weekCount];
        var expenses = new long[weekCount];

        foreach (var entry in current)
        {
            var offset = entry.Date.DayNumber - start.DayNumber;
            if (offset < 0 || offset >= totalDays)
            {
                continue;
            }

            var week = offset / DaysPerWeek;
            if (entry.Type == TransactionType.Income)
            {
                income[week] += entry.AmountCents;
            }
            else
            {
                expenses[week] += entry.AmountCents;
            }
        }

        return Enumerable.Range(0, weekCount)
            .Select(i =>
            {
                var weekStart = start.AddDays(i * DaysPerWeek);
                var rawEnd = start.AddDays((i + 1) * DaysPerWeek);
                return new WeekSlice(weekStart, rawEnd > end ? end : rawEnd, income[i], expenses[i]);
            })
            .ToList();
    }

    private static Delta DeltaOf(long current, long previous) => new(current, previous, current - previous, PercentChange(current, previous));
}
