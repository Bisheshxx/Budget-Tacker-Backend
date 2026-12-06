using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Abstractions.Authorization;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.Recurring;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Recurring.DeleteRecurring;

internal sealed class DeleteRecurringHandler(IRecurringTransactionRepository templates, IHouseholdAccess access, ICurrentUser user)
    : ICommandHandler<DeleteRecurringCommand, Result>
{
    public async ValueTask<Result> Handle(DeleteRecurringCommand command, CancellationToken cancellationToken)
    {
        var (template, membership) = await TemplateAccess.FindAsync(templates, access, command.RecurringId, cancellationToken);
        if (template is null || membership is null)
        {
            return Result.Failure(RecurringErrors.NotFound);
        }

        if (!HouseholdPolicy.CanDeleteTemplate(membership.Role, membership.Permissions, user.Id, template.CreatedBy))
        {
            return Result.Failure(RecurringErrors.DeleteNotAllowed);
        }

        await templates.RemoveAsync(template, cancellationToken);
        return Result.Success();
    }
}
