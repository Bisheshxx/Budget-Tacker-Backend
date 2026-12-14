using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Abstractions.Authorization;
using BudgetTracker.Domain.Categories;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.Recurring;
using BudgetTracker.Domain.SharedKernel;
using BudgetTracker.Domain.Transactions;
using Mediator;

namespace BudgetTracker.Application.Transactions.UpdateTransaction;

internal sealed class UpdateTransactionHandler(
    ITransactionRepository transactions,
    ICategoryRepository categories,
    IRecurringTransactionRepository templates,
    IHouseholdAccess access,
    ICurrentUser user,
    TimeProvider clock) : ICommandHandler<UpdateTransactionCommand, Result<TransactionResponse>>
{
    public async ValueTask<Result<TransactionResponse>> Handle(UpdateTransactionCommand command, CancellationToken cancellationToken)
    {
        var transaction = await transactions.GetAsync(command.TransactionId, cancellationToken);
        var membership = transaction is null ? null : await access.FindAsync(transaction.HouseholdId, cancellationToken);
        if (transaction is null || membership is null)
        {
            return TransactionErrors.NotFound;
        }

        if (!HouseholdPolicy.CanEditEntry(membership.Role, membership.Permissions, user.Id, transaction.CreatedBy))
        {
            return TransactionErrors.EditNotAllowed;
        }

        if (!await TransactionValidation.CategoryUsableAsync(categories, command.CategoryId, transaction.HouseholdId, cancellationToken))
        {
            return TransactionErrors.CategoryUnavailable;
        }

        var template = transaction.RecurringTransactionId is { } templateId ? await templates.GetAsync(templateId, cancellationToken) : null;
        var updated = transaction.Update(
            user.Id,
            command.Version,
            command.CategoryId,
            command.Type,
            command.AmountCents,
            command.Note,
            command.TransactionDate,
            template?.Name,
            clock.GetUtcNow());

        return updated.IsFailure ? updated.Error : TransactionResponse.From(transaction, template?.CreatedBy);
    }
}
