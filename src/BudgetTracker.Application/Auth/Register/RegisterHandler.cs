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

        var userId = created.Value;
        var now = clock.GetUtcNow();
        var zone = command.TimeZone is { } tz && TimeZoneInfo.TryFindSystemTimeZoneById(tz, out _) ? tz : "UTC";

        var personal = Household.CreatePersonal(
            Guid.CreateVersion7(),
            userId,
            new HouseholdSettings(PersonalName, DefaultCurrency, 1, zone, Permissions.Defaults),
            now);
        if (personal.IsFailure)
        {
            return personal.Error;
        }

        profiles.Add(UserProfile.Register(userId, command.Email.Trim(), now));
        households.Add(personal.Value);
        return new RegisterResponse(ConfirmationRequired: true);
    }
}
