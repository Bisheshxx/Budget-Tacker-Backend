using BudgetTracker.Domain.Transactions;

namespace BudgetTracker.Application.Transactions;

/// <summary>
/// A transaction on the wire. <c>RecurringOwnerId</c> is the creator of the template that posted it (null for
/// ordinary entries or when the template is gone): the frontend names "whose" auto-posted entry it is.
/// </summary>
public sealed record TransactionResponse(
    Guid Id,
    Guid HouseholdId,
    Guid? CategoryId,
    TransactionType Type,
    int AmountCents,
    string? Note,
    DateOnly TransactionDate,
    DateTimeOffset CreatedAt,
    Guid? CreatedBy,
    Guid? UpdatedBy,
    DateTimeOffset? UpdatedAt,
    int Version,
    Guid? RecurringTransactionId,
    Guid? RecurringOwnerId)
{
    internal static TransactionResponse From(Transaction t, Guid? recurringOwnerId) => new(
        t.Id, t.HouseholdId, t.CategoryId, t.Type, t.AmountCents, t.Note, t.TransactionDate, t.CreatedAt,
        t.CreatedBy, t.UpdatedBy, t.UpdatedAt, t.Version, t.RecurringTransactionId, recurringOwnerId);
}
