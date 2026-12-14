using BudgetTracker.Domain.SharedKernel;

namespace BudgetTracker.Domain.Recurring;

/// <summary>
/// A resolved occurrence: <c>confirmed</c> (posted, linked to its transaction) or <c>skipped</c> (undone, or
/// skipped ahead of time). Due is computed, never stored. Unique per (template, date). Its own aggregate because
/// the set is unbounded. Confirmed rows are written only by the server's idempotent reconcile (raw SQL).
/// </summary>
public sealed class RecurringOccurrence : AggregateRoot<Guid>
{
    private RecurringOccurrence()
    {
    }

    private RecurringOccurrence(Guid id, Guid recurringTransactionId, DateOnly occurrenceDate, DateTimeOffset now)
        : base(id)
    {
        RecurringTransactionId = recurringTransactionId;
        OccurrenceDate = occurrenceDate;
        Status = OccurrenceStatus.Skipped;
        CreatedAt = now;
    }

    public Guid RecurringTransactionId { get; private set; }

    public DateOnly OccurrenceDate { get; private set; }

    public OccurrenceStatus Status { get; private set; }

    public Guid? TransactionId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Skip an occurrence before it posts, so Due treats it as resolved.</summary>
    public static RecurringOccurrence SkipAhead(Guid id, Guid recurringTransactionId, DateOnly date, DateTimeOffset now) =>
        new(id, recurringTransactionId, date, now);

    /// <summary>Undo a posted occurrence: it stays resolved as skipped, so it never re-posts. Idempotent.</summary>
    public void MarkUndone()
    {
        Status = OccurrenceStatus.Skipped;
        TransactionId = null;
    }
}
