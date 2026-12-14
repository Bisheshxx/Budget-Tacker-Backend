using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Abstractions.Persistence;
using BudgetTracker.Domain.SharedKernel;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace BudgetTracker.Application.Profile.GetProfile;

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
                p.GoalEmailsEnabled,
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
            profile.OnboardingCompletedAt,
            profile.GoalEmailsEnabled);
    }
}
