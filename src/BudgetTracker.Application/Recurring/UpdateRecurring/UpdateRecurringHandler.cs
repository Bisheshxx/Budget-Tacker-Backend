using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Abstractions.Authorization;
using BudgetTracker.Domain.Categories;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.Recurring;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Recurring.UpdateRecurring;

internal sealed class UpdateRecurringHandler(
    IRecurringTransactionRepository templates,
    ICategoryRepository categories,
    IHouseholdAccess access,
    ICurrentUser user,
    TimeProvider clock) : ICommandHandler<UpdateRecurringCommand, Result<RecurringTransactionResponse>>
{
    public async ValueTask<Result<RecurringTransactionResponse>> Handle(UpdateRecurringCommand command, CancellationToken cancellationToken)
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

        if (!await RecurringValidation.CategoryUsableAsync(categories, command.CategoryId, template.HouseholdId, cancellationToken))
        {
            return RecurringErrors.CategoryUnavailable;
        }

        var updated = template.Update(command.ToFields(), HouseholdCalendar.Today(clock.GetUtcNow(), membership.TimeZone));
        return updated.IsFailure ? updated.Error : RecurringTransactionResponse.From(template);
    }
}
