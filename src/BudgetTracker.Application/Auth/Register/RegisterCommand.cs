using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Abstractions.Events;
using BudgetTracker.Application.Households;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.Profiles;
using BudgetTracker.Domain.SharedKernel;
using FluentValidation;
using Mediator;

namespace BudgetTracker.Application.Auth.Register;

/// <summary>
/// Sign up. One transaction creates the account, the profile, the Personal household and its Admin membership;
/// the confirmation email goes out after the commit. <c>TimeZone</c> seeds the Personal household (UTC if omitted).
/// </summary>
public sealed record RegisterCommand(string Email, string Password, string? TimeZone) : ICommand<Result<RegisterResponse>>;

public sealed record RegisterResponse(bool ConfirmationRequired);

internal sealed class RegisterValidator : AbstractValidator<RegisterCommand>
{
    public RegisterValidator()
    {
        RuleFor(x => x.Email).AccountEmail();
        RuleFor(x => x.Password).NotEmpty().MaximumLength(256);
    }
}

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

/// <summary>After the account is committed, email the confirmation link.</summary>
internal sealed class SendConfirmationOnRegistered(IIdentityService identity) : IDomainEventConsumer<UserRegistered>
{
    public Task HandleAsync(UserRegistered domainEvent, CancellationToken cancellationToken) =>
        identity.SendConfirmationAsync(domainEvent.UserId, cancellationToken);
}

internal static class AccountValidation
{
    public static IRuleBuilderOptions<T, string> AccountEmail<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().WithMessage("Enter your email address.").WithErrorCode(InvalidEmail)
            .MaximumLength(254).WithMessage("That email address is too long.").WithErrorCode(InvalidEmail)
            .EmailAddress().WithMessage("Enter a valid email address.").WithErrorCode(InvalidEmail);

    private const string InvalidEmail = "auth.invalid-email";
}
