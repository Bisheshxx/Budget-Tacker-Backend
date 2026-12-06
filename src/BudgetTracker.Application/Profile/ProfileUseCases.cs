using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Abstractions.Persistence;
using BudgetTracker.Application.Households;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.Profiles;
using BudgetTracker.Domain.SharedKernel;
using FluentValidation;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace BudgetTracker.Application.Profile;

/// <summary>
/// The frontend's <c>UserProfile</c>. <c>Currency</c> and <c>BudgetPeriodStartDay</c> are projected from the
/// Personal household (Q11); <c>AuthUserId</c> equals <c>Id</c> (Q6).
/// </summary>
public sealed record UserProfileResponse(
    Guid Id,
    Guid AuthUserId,
    string? DisplayName,
    string? Email,
    string? AvatarUrl,
    string Currency,
    int BudgetPeriodStartDay,
    int MonthlyBudgetTargetCents,
    DateTimeOffset? OnboardingCompletedAt);

public static class ProfileErrors
{
    public static Error NotFound { get; } = Error.NotFound("profile.not-found", "No profile exists yet.");
}

// ---- get --------------------------------------------------------------------

public sealed record GetProfileQuery : IQuery<Result<UserProfileResponse>>;

internal sealed class GetProfileHandler(IReadDb db, ICurrentUser user) : IQueryHandler<GetProfileQuery, Result<UserProfileResponse>>
{
    public async ValueTask<Result<UserProfileResponse>> Handle(GetProfileQuery query, CancellationToken cancellationToken)
    {
        var actor = user.Id;
        var profile = await db.Profiles
            .Where(p => p.Id == actor)
            .Select(p => new
            {
                p.Id,
                p.DisplayName,
                p.Email,
                p.AvatarUrl,
                p.MonthlyBudgetTargetCents,
                p.OnboardingCompletedAt,
                Personal = db.Households
                    .Where(h => h.PersonalOwnerId == actor)
                    .Select(h => new { h.Settings.Currency, h.Settings.PeriodStartDay })
                    .FirstOrDefault(),
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (profile is null)
        {
            return ProfileErrors.NotFound;
        }

        return new UserProfileResponse(
            profile.Id,
            profile.Id,
            profile.DisplayName,
            profile.Email,
            profile.AvatarUrl,
            profile.Personal?.Currency ?? Auth.Register.RegisterHandler.DefaultCurrency,
            profile.Personal?.PeriodStartDay ?? 1,
            profile.MonthlyBudgetTargetCents,
            profile.OnboardingCompletedAt);
    }
}

// ---- update -----------------------------------------------------------------

/// <summary>
/// All five fields, as in the frontend's <c>ProfileUpdate</c>. Any non-null <c>OnboardingCompletedAt</c> means
/// "complete": the server stamps its own time once; null never un-onboards.
/// </summary>
public sealed record UpdateProfileCommand(
    string? DisplayName,
    string Currency,
    int BudgetPeriodStartDay,
    int MonthlyBudgetTargetCents,
    DateTimeOffset? OnboardingCompletedAt) : ICommand<Result<UserProfileResponse>>;

internal sealed class UpdateProfileValidator : AbstractValidator<UpdateProfileCommand>
{
    public UpdateProfileValidator()
    {
        RuleFor(x => x.DisplayName).MaximumLength(80);
        RuleFor(x => x.Currency).CurrencyCode();
        RuleFor(x => x.BudgetPeriodStartDay).InclusiveBetween(1, 28);
        RuleFor(x => x.MonthlyBudgetTargetCents).GreaterThanOrEqualTo(0);
    }
}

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

        profile.Update(command.DisplayName, command.MonthlyBudgetTargetCents, command.OnboardingCompletedAt is not null, clock.GetUtcNow());

        return new UserProfileResponse(
            profile.Id,
            profile.Id,
            profile.DisplayName,
            profile.Email,
            profile.AvatarUrl,
            personal.Settings.Currency,
            personal.Settings.PeriodStartDay,
            profile.MonthlyBudgetTargetCents,
            profile.OnboardingCompletedAt);
    }
}
