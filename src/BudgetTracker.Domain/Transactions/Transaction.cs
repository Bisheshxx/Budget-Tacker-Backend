using BudgetTracker.Domain.SharedKernel;

namespace BudgetTracker.Domain.Transactions;

public enum TransactionType
{
    Income,
    Expense,
}

/// <summary>
/// One ledger entry. Never moves between households; amount is positive integer cents; <see cref="Version"/>
/// increments on every edit (optimistic concurrency). An entry posted by a recurring template has no author
/// (<see cref="CreatedBy"/> null) and, saved without a note, takes the template's name.
/// </summary>
public sealed class Transaction : AggregateRoot<Guid>
{
    public const int MaxNoteLength = 500;

    private Transaction()
    {
    }

    private Transaction(
        Guid id,
        Guid householdId,
        Guid? createdBy,
        Guid? categoryId,
        TransactionType type,
        int amountCents,
        string? note,
        DateOnly transactionDate,
        Guid? recurringTransactionId,
        DateTimeOffset now)
        : base(id)
    {
        HouseholdId = householdId;
        CreatedBy = createdBy;
        CategoryId = categoryId;
        Type = type;
        AmountCents = amountCents;
        Note = note;
        TransactionDate = transactionDate;
        RecurringTransactionId = recurringTransactionId;
        CreatedAt = now;
        Version = 1;
    }

    public Guid HouseholdId { get; private set; }

    public Guid? CategoryId { get; private set; }

    public TransactionType Type { get; private set; }

    public int AmountCents { get; private set; }

    public string? Note { get; private set; }

    public DateOnly TransactionDate { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>The author; null for an entry auto-posted by a recurring template.</summary>
    public Guid? CreatedBy { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public DateTimeOffset? UpdatedAt { get; private set; }

    public int Version { get; private set; }

    public Guid? RecurringTransactionId { get; private set; }

    /// <summary>An entry a member writes by hand. Clients can never link it to a template.</summary>
    public static Result<Transaction> Record(
        Guid id,
        Guid householdId,
        Guid author,
        Guid? categoryId,
        TransactionType type,
        int amountCents,
        string? note,
        DateOnly transactionDate,
        DateTimeOffset now)
    {
        if (amountCents <= 0)
        {
            return TransactionErrors.AmountNotPositive;
        }

        return new Transaction(id, householdId, author, categoryId, type, amountCents, Clean(note), transactionDate, null, now);
    }

    /// <summary>The note rule for every writer: a template-linked entry saved without a note takes the template's name.</summary>
    public static string? NoteFor(string? note, string? templateName) =>
        Clean(note) ?? (templateName is null ? null : Clean(templateName));

    public Result Update(
        Guid actor,
        int expectedVersion,
        Guid? categoryId,
        TransactionType type,
        int amountCents,
        string? note,
        DateOnly transactionDate,
        string? templateName,
        DateTimeOffset now)
    {
        if (expectedVersion != Version)
        {
            return Result.Failure(TransactionErrors.StaleVersion);
        }

        if (amountCents <= 0)
        {
            return Result.Failure(TransactionErrors.AmountNotPositive);
        }

        CategoryId = categoryId;
        Type = type;
        AmountCents = amountCents;
        Note = RecurringTransactionId is null ? Clean(note) : NoteFor(note, templateName);
        TransactionDate = transactionDate;
        UpdatedBy = actor;
        UpdatedAt = now;
        Version++;
        return Result.Success();
    }

    private static string? Clean(string? note) => string.IsNullOrWhiteSpace(note) ? null : note.Trim();
}
