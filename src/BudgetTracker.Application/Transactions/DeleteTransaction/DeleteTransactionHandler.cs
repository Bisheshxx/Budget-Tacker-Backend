using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Abstractions.Authorization;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.Recurring;
using BudgetTracker.Domain.SharedKernel;
using BudgetTracker.Domain.Transactions;
using Mediator;

namespace BudgetTracker.Application.Transactions.DeleteTransaction;

internal sealed class DeleteTransactionHandler(
    ITransactionRepository transactions,
    IRecurringOccurrenceRepository occurrences,
    IHouseholdAccess access,
    ICurrentUser user) : ICommandHandler<DeleteTransactionCommand, Result>
{
    public async ValueTask<Result> Handle(DeleteTransactionCommand command, CancellationToken cancellationToken)
    {
        var transaction = await transactions.GetAsync(command.TransactionId, cancellationToken);
        var membership = transaction is null ? null : await access.FindAsync(transaction.HouseholdId, cancellationToken);
        if (transaction is null || membership is null)
        {
            return Result.Failure(TransactionErrors.NotFound);
        }

        if (!HouseholdPolicy.CanDeleteEntry(membership.Role, membership.Permissions, user.Id, transaction.CreatedBy))
        {
            return Result.Failure(TransactionErrors.DeleteNotAllowed);
        }

        if (transaction.RecurringTransactionId is not null
            && await occurrences.FindByTransactionAsync(transaction.Id, cancellationToken) is { } occurrence)
        {
            occurrence.MarkUndone();
        }

        transactions.Remove(transaction);
        return Result.Success();
    }
}
