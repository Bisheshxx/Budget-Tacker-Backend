using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Abstractions.Authorization;
using BudgetTracker.Domain.Categories;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.Recurring;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Recurring.CreateRecurring;

internal sealed class CreateRecurringHandler(
    IRecurringTransactionRepository templates,
    ICategoryRepository categories,
    IHouseholdAccess access,
    ICurrentUser user,
    TimeProvider clock) : ICommandHandler<CreateRecurringCommand, Result<RecurringTransactionResponse>>
{
    public async ValueTask<Result<RecurringTransactionResponse>> Handle(CreateRecurringCommand command, CancellationToken cancellationToken)
    {
        var membership = await access.FindAsync(command.HouseholdId, cancellationToken);
        if (membership is null)
        {
            return HouseholdErrors.NotAMember;
        }

        if (!await RecurringValidation.CategoryUsableAsync(categories, command.CategoryId, command.HouseholdId, cancellationToken))
        {
            return RecurringErrors.CategoryUnavailable;
        }

        var now = clock.GetUtcNow();
        var created = RecurringTransaction.Create(
            Guid.CreateVersion7(),
            command.HouseholdId,
            user.Id,
            command.ToFields(),
            HouseholdCalendar.Today(now, membership.TimeZone),
            now);
        if (created.IsFailure)
        {
            return created.Error;
        }

        templates.Add(created.Value);
        return RecurringTransactionResponse.From(created.Value);
    }
}
