using BudgetTracker.Domain.Profiles;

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
    DateTimeOffset? OnboardingCompletedAt,
    bool GoalEmailsEnabled);
