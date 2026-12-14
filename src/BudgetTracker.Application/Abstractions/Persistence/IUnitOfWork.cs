using BudgetTracker.Domain.SharedKernel;

namespace BudgetTracker.Application.Abstractions.Persistence;

/// <summary>Commits a command's changes. Only the unit-of-work behavior calls this; handlers never do.</summary>
public interface IUnitOfWork
{
    Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Saves tracked changes. Throws <see cref="UniqueConstraintViolationException"/> or
    /// <see cref="ConcurrencyConflictException"/> for those database outcomes.
    /// </summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>Takes (and clears) the events raised by every tracked aggregate.</summary>
    IReadOnlyList<IDomainEvent> TakeDomainEvents();

    /// <summary>Discards tracked changes after a failed command so nothing leaks into a later save.</summary>
    void DiscardChanges();
}

public interface IUnitOfWorkTransaction : IAsyncDisposable
{
    Task CommitAsync(CancellationToken cancellationToken);

    Task RollbackAsync(CancellationToken cancellationToken);
}

/// <summary>A unique index rejected the write (a race the handler's own check could not see).</summary>
public sealed class UniqueConstraintViolationException(string constraintName, Exception inner)
    : Exception($"Unique constraint '{constraintName}' was violated.", inner)
{
    public string ConstraintName { get; } = constraintName;
}

/// <summary>An optimistic-concurrency token did not match: someone else saved first.</summary>
public sealed class ConcurrencyConflictException(Exception inner)
    : Exception("The row was changed by someone else.", inner);
