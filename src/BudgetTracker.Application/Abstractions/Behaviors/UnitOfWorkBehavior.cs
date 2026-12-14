using BudgetTracker.Application.Abstractions.Events;
using BudgetTracker.Application.Abstractions.Persistence;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Abstractions.Behaviors;

/// <summary>
/// Marks a command that must not run inside one database transaction: its effects (a failed-login count, a
/// revoked token family, one transaction per posted occurrence) have to persist even when the result is a failure.
/// Successful changes are still saved once at the end.
/// </summary>
public interface INoTransaction;

/// <summary>
/// Commands only. Wraps the handler in a database transaction, saves and commits on success, rolls back on
/// failure, then dispatches the domain events raised along the way. Handlers never call SaveChanges.
/// A unique-index or concurrency race the handler could not see becomes its documented error, not a 500.
/// </summary>
public sealed class UnitOfWorkBehavior<TMessage, TResponse>(IUnitOfWork unitOfWork, DomainEventDispatcher events)
    : IPipelineBehavior<TMessage, TResponse>
    where TMessage : IMessage
{
    public async ValueTask<TResponse> Handle(
        TMessage message,
        MessageHandlerDelegate<TMessage, TResponse> next,
        CancellationToken cancellationToken)
    {
        if (message is not IBaseCommand)
        {
            return await next(message, cancellationToken);
        }

        if (message is INoTransaction)
        {
            return await RunAsync(message, next, transaction: null, cancellationToken);
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        return await RunAsync(message, next, transaction, cancellationToken);
    }

    private async ValueTask<TResponse> RunAsync(
        TMessage message,
        MessageHandlerDelegate<TMessage, TResponse> next,
        IUnitOfWorkTransaction? transaction,
        CancellationToken cancellationToken)
    {
        var response = await next(message, cancellationToken);
        if (response is Result { IsFailure: true })
        {
            unitOfWork.DiscardChanges();
            if (transaction is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
            }

            return response;
        }

        var raised = unitOfWork.TakeDomainEvents();
        Error? raceError = null;
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }
        }
        catch (UniqueConstraintViolationException ex) when (ConstraintErrors.For(ex.ConstraintName) is not null)
        {
            raceError = ConstraintErrors.For(ex.ConstraintName);
        }
        catch (ConcurrencyConflictException)
        {
            raceError = Domain.Transactions.TransactionErrors.StaleVersion;
        }

        if (raceError is not null)
        {
            unitOfWork.DiscardChanges();
            if (transaction is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
            }

            return ResultFactory<TResponse>.Failure(raceError);
        }

        await events.DispatchAsync(raised, cancellationToken);
        return response;
    }
}
