using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.Profiles;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Auth.Register;

internal sealed class RegisterHandler(
    IIdentityService identity,
    IUserProfileRepository profiles,
    IHouseholdRepository households,
    TimeProvider clock) : ICommandHandler<RegisterCommand, Result<RegisterResponse>>
{
    public const string PersonalName = "Personal";
    public const string DefaultCurrency = "USD";

    public async ValueTask<Result<RegisterResponse>> Handle(RegisterCommand command, CancellationToken cancellationToken)
    {
        var created = await identity.CreateUserAsync(command.Email.Trim(), command.Password, cancellationToken);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var opened = NewAccount.Open(profiles, households, created.Value, command.Email.Trim(), command.TimeZone, clock.GetUtcNow());
        return opened.IsFailure ? opened.Error : new RegisterResponse(ConfirmationRequired: true);
    }
}
