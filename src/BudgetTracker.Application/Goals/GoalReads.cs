using BudgetTracker.Application.Abstractions.Persistence;
using BudgetTracker.Application.Profile;
using BudgetTracker.Domain.Goals;
using BudgetTracker.Domain.SharedKernel;
using BudgetTracker.Domain.Transactions;
using Microsoft.EntityFrameworkCore;

namespace BudgetTracker.Application.Goals;

/// <summary>
/// Shared reads for Goals. Goals are user-scoped: every read starts from the caller's own Personal household and
/// filters goals by the caller's id; another user's goal is simply never found.
/// </summary>
internal static class GoalReads
{
    /// <summary>Every account has a Personal household from registration, so this only happens to a half-made account.</summary>
    public static Error NoPersonalHousehold => ProfileErrors.NotFound;

    public static async Task<PersonalLedger?> LedgerAsync(IReadDb db, Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var personal = await db.Households
            .Where(h => h.PersonalOwnerId == userId)
            .Select(h => new { h.Id, h.Settings.Currency, h.Settings.PeriodStartDay, h.Settings.TimeZone })
            .FirstOrDefaultAsync(cancellationToken);

        return personal is null
            ? null
            : new PersonalLedger(personal.Id, personal.Currency, personal.PeriodStartDay, HouseholdCalendar.Today(now, personal.TimeZone));
    }

    /// <summary>Every expense in the Personal household within the window (income ignored).</summary>
    public static Task<long> SpentAsync(IReadDb db, Guid householdId, GoalWindow window, CancellationToken cancellationToken) =>
        db.Transactions
            .Where(t => t.HouseholdId == householdId && t.Type == TransactionType.Expense
                && t.TransactionDate >= window.Start && t.TransactionDate < window.End)
            .SumAsync(t => (long)t.AmountCents, cancellationToken);

    /// <summary>Materializes goals with their live spending, in one query (a correlated sum per goal).</summary>
    public static async Task<List<GoalResponse>> ToResponsesAsync(
        IReadDb db,
        IQueryable<Goal> goals,
        PersonalLedger ledger,
        CancellationToken cancellationToken)
    {
        var householdId = ledger.HouseholdId;
        var rows = await goals
            .Select(g => new
            {
                Goal = g,
                Spent = db.Transactions
                    .Where(t => t.HouseholdId == householdId && t.Type == TransactionType.Expense
                        && t.TransactionDate >= g.WindowStart && t.TransactionDate < g.WindowEnd)
                    .Sum(t => (long)t.AmountCents),
            })
            .ToListAsync(cancellationToken);

        return rows.Select(r => GoalResponse.From(r.Goal, r.Spent, ledger)).ToList();
    }
}
