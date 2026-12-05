using BudgetTracker.Application.Abstractions;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Households.UpdateHouseholdSettings;

internal sealed class UpdateHouseholdSettingsHandler(IHouseholdRepository households, ICurrentUser user)
    : ICommandHandler<UpdateHouseholdSettingsCommand, Result<HouseholdResponse>>
{
    public async ValueTask<Result<HouseholdResponse>> Handle(UpdateHouseholdSettingsCommand command, CancellationToken cancellationToken)
    {
        var household = await households.GetAsync(command.HouseholdId, cancellationToken);
        if (household is null)
        {
            return Result.Failure<HouseholdResponse>(HouseholdErrors.NotAMember);
        }

        var settings = new HouseholdSettings(
            command.Name.Trim(), command.Currency, command.PeriodStartDay, command.TimeZone, command.Permissions.ToDomain());

        var updated = household.UpdateSettings(user.Id, settings);
        return updated.IsFailure
            ? Result.Failure<HouseholdResponse>(updated.Error)
            : Result.Success(HouseholdResponse.For(household, user.Id));
    }
}
