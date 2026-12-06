using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Profile.UpdateProfile;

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
