using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Abstractions.Authorization;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.Recurring;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Recurring.DeactivateRecurring;

internal sealed class DeactivateRecurringHandler(
    IRecurringTransactionRepository templates,
    IHouseholdAccess access,
    ICurrentUser user,
    TimeProvider clock) : ICommandHandler<DeactivateRecurringCommand, Result<RecurringTransactionResponse>>
{
    public async ValueTask<Result<RecurringTransactionResponse>> Handle(DeactivateRecurringCommand command, CancellationToken cancellationToken)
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

        template.Deactivate(clock.GetUtcNow());
        return RecurringTransactionResponse.From(template);
    }
}
