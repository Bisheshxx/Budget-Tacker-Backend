using BudgetTracker.Application.Abstractions;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Households.CreateHousehold;

internal sealed class CreateHouseholdHandler(
    IHouseholdRepository households,
    ICurrentUser user,
    TimeProvider clock) : ICommandHandler<CreateHouseholdCommand, Result<HouseholdResponse>>
{
    public ValueTask<Result<HouseholdResponse>> Handle(CreateHouseholdCommand command, CancellationToken cancellationToken)
    {
        var settings = new HouseholdSettings(
            command.Name.Trim(), command.Currency, command.PeriodStartDay, command.TimeZone, Permissions.Defaults);

        var created = Household.CreateGroup(Guid.CreateVersion7(), user.Id, settings, clock.GetUtcNow());
        if (created.IsFailure)
        {
            return ValueTask.FromResult(Result.Failure<HouseholdResponse>(created.Error));
        }

        households.Add(created.Value);
        return ValueTask.FromResult(Result.Success(HouseholdResponse.For(created.Value, user.Id)));
    }
}
