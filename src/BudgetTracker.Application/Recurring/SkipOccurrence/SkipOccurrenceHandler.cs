using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Abstractions.Authorization;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.Recurring;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Recurring.SkipOccurrence;

internal sealed class SkipOccurrenceHandler(
    IRecurringTransactionRepository templates,
    IRecurringOccurrenceRepository occurrences,
    IHouseholdAccess access,
    ICurrentUser user,
    TimeProvider clock) : ICommandHandler<SkipOccurrenceCommand, Result<RecurringOccurrenceResponse>>
{
    public async ValueTask<Result<RecurringOccurrenceResponse>> Handle(SkipOccurrenceCommand command, CancellationToken cancellationToken)
    {
        var (template, membership) = await TemplateAccess.FindAsync(templates, access, command.RecurringId, cancellationToken);
        if (template is null || membership is null)
        {
            return RecurringErrors.NotFound;
        }

        if (!HouseholdPolicy.CanChangeTemplate(membership.Role, membership.Permissions, user.Id, template.CreatedBy))
        {
            return RecurringErrors.EditNotAllowed;
        }

        if (!RecurrenceCalculator.IsOccurrence(template.Schedule, command.OccurrenceDate))
        {
            return RecurringErrors.NotADueDate;
        }

        var existing = await occurrences.FindAsync(template.Id, command.OccurrenceDate, cancellationToken);
        if (existing is not null)
        {
            return existing.Status == OccurrenceStatus.Skipped
                ? RecurringOccurrenceResponse.From(existing)
                : RecurringErrors.AlreadyConfirmed;
        }

        var skipped = RecurringOccurrence.SkipAhead(Guid.CreateVersion7(), template.Id, command.OccurrenceDate, clock.GetUtcNow());
        occurrences.Add(skipped);
        return RecurringOccurrenceResponse.From(skipped);
    }
}
