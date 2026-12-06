using BudgetTracker.Application.Abstractions.Persistence;
using BudgetTracker.Domain.Transactions;

namespace BudgetTracker.Application.Transactions;

internal static class TransactionReads
{
    /// <summary>Projects to the wire shape, looking up the template's creator for auto-posted entries.</summary>
    public static IQueryable<TransactionResponse> ToResponses(this IQueryable<Transaction> rows, IReadDb db) =>
        rows.Select(t => new TransactionResponse(
            t.Id, t.HouseholdId, t.CategoryId, t.Type, t.AmountCents, t.Note, t.TransactionDate, t.CreatedAt,
            t.CreatedBy, t.UpdatedBy, t.UpdatedAt, t.Version, t.RecurringTransactionId,
            db.RecurringTransactions.Where(r => r.Id == t.RecurringTransactionId).Select(r => r.CreatedBy).FirstOrDefault()));
}
