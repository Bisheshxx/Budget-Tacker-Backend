using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Abstractions.Authorization;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.Recurring;
using BudgetTracker.Domain.SharedKernel;
using BudgetTracker.Domain.Transactions;
using Mediator;

namespace BudgetTracker.Application.Recurring.UndoOccurrence;

internal sealed class UndoOccurrenceHandler(
    IRecurringOccurrenceRepository occurrences,
    IRecurringTransactionRepository templates,
    ITransactionRepository transactions,
    IHouseholdAccess access,
    ICurrentUser user) : ICommandHandler<UndoOccurrenceCommand, Result<RecurringOccurrenceResponse>>
{
    public async ValueTask<Result<RecurringOccurrenceResponse>> Handle(UndoOccurrenceCommand command, CancellationToken cancellationToken)
    {
        var occurrence = await occurrences.GetAsync(command.OccurrenceId, cancellationToken);
        var (template, membership) = occurrence is null
            ? (null, null)
            : await TemplateAccess.FindAsync(templates, access, occurrence.RecurringTransactionId, cancellationToken);
        if (occurrence is null || template is null || membership is null)
        {
            return RecurringErrors.OccurrenceNotFound;
        }

        if (occurrence.TransactionId is { } transactionId && await transactions.GetAsync(transactionId, cancellationToken) is { } posted)
        {
            if (!HouseholdPolicy.CanDeleteEntry(membership.Role, membership.Permissions, user.Id, posted.CreatedBy))
            {
                return TransactionErrors.DeleteNotAllowed;
            }

            transactions.Remove(posted);
        }

        occurrence.MarkUndone();
        return RecurringOccurrenceResponse.From(occurrence);
    }
}
