using BudgetTracker.Application.Abstractions;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.Profiles;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Profile.UpdateProfile;

internal sealed class UpdateProfileHandler(
    IUserProfileRepository profiles,
    IHouseholdRepository households,
    ICurrentUser user,
    TimeProvider clock) : ICommandHandler<UpdateProfileCommand, Result<UserProfileResponse>>
{
    public async ValueTask<Result<UserProfileResponse>> Handle(UpdateProfileCommand command, CancellationToken cancellationToken)
    {
        var profile = await profiles.GetAsync(user.Id, cancellationToken);
        var personal = await households.GetPersonalAsync(user.Id, cancellationToken);
        if (profile is null || personal is null)
        {
            return ProfileErrors.NotFound;
        }

        var settings = personal.Settings with { Currency = command.Currency, PeriodStartDay = command.BudgetPeriodStartDay };
        var updated = personal.UpdateSettings(user.Id, settings);
        if (updated.IsFailure)
        {
            return updated.Error;
        }

        profile.Update(command.DisplayName, command.MonthlyBudgetTargetCents, command.OnboardingCompletedAt is not null, clock.GetUtcNow(), command.GoalEmailsEnabled);

        return new UserProfileResponse(
            profile.Id,
            profile.Id,
            profile.DisplayName,
            profile.Email,
            profile.AvatarUrl,
            personal.Settings.Currency,
            personal.Settings.PeriodStartDay,
            profile.MonthlyBudgetTargetCents,
            profile.OnboardingCompletedAt,
            profile.GoalEmailsEnabled);
    }
}
