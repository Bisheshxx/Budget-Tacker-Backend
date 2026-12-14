using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Profile.UpdateProfile;

/// <summary>
/// All five fields, as in the frontend's <c>ProfileUpdate</c>. Any non-null <c>OnboardingCompletedAt</c> means
/// "complete": the server stamps its own time once; null never un-onboards. <c>GoalEmailsEnabled</c> is optional:
/// null leaves it unchanged, so clients that don't know about Goals keep working.
/// </summary>
public sealed record UpdateProfileCommand(
    string? DisplayName,
    string Currency,
    int BudgetPeriodStartDay,
    int MonthlyBudgetTargetCents,
    DateTimeOffset? OnboardingCompletedAt,
    bool? GoalEmailsEnabled = null) : ICommand<Result<UserProfileResponse>>;
