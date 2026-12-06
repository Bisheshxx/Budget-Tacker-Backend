namespace BudgetTracker.Domain.Recurring;

public interface IRecurringTransactionRepository
{
    Task<RecurringTransaction?> GetAsync(Guid id, CancellationToken cancellationToken);

    void Add(RecurringTransaction template);

    /// <summary>Deletes the template in the current unit of work: unlinks its transactions, then removes it (occurrences cascade).</summary>
    Task RemoveAsync(RecurringTransaction template, CancellationToken cancellationToken);
}

public interface IRecurringOccurrenceRepository
{
    Task<RecurringOccurrence?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<RecurringOccurrence?> FindAsync(Guid recurringTransactionId, DateOnly date, CancellationToken cancellationToken);

    /// <summary>The occurrence that posted <paramref name="transactionId"/>, if any.</summary>
    Task<RecurringOccurrence?> FindByTransactionAsync(Guid transactionId, CancellationToken cancellationToken);

    void Add(RecurringOccurrence occurrence);
}
