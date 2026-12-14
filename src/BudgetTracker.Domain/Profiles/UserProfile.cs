using BudgetTracker.Domain.SharedKernel;

namespace BudgetTracker.Domain.Profiles;

/// <summary>
/// A person's profile. Its id equals the login's user id (Q6). Currency and Period day are not here: they live
/// on the Personal household (Q11). The budget target is deprecated but kept (CONTEXT.md, "Budget Target").
/// </summary>
public sealed class UserProfile : AggregateRoot<Guid>
{
    private UserProfile()
    {
    }

    private UserProfile(Guid id, string? email, DateTimeOffset now)
        : base(id)
    {
        Email = email;
        CreatedAt = now;
    }

    public string? DisplayName { get; private set; }

    public string? Email { get; private set; }

    public string? AvatarUrl { get; private set; }

    public int MonthlyBudgetTargetCents { get; private set; }

    /// <summary>Opt-in: email the user when they meet a Goal (ADR 0015).</summary>
    public bool GoalEmailsEnabled { get; private set; }

    /// <summary>Null until Onboarding is completed: the canonical "onboarded" marker.</summary>
    public DateTimeOffset? OnboardingCompletedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static UserProfile Register(Guid userId, string? email, DateTimeOffset now)
    {
        var profile = new UserProfile(userId, email, now);
        profile.Raise(new UserRegistered(userId));
        return profile;
    }

    /// <summary>
    /// Saves the editable fields. A request to complete onboarding stamps the server's time once; the client's
    /// value only signals intent, and nothing ever un-onboards a profile.
    /// </summary>
    public void Update(string? displayName, int monthlyBudgetTargetCents, bool completeOnboarding, DateTimeOffset now, bool? goalEmailsEnabled = null)
    {
        GoalEmailsEnabled = goalEmailsEnabled ?? GoalEmailsEnabled;
        DisplayName = string.IsNullOrWhiteSpace(displayName) ? null : displayName.Trim();
        MonthlyBudgetTargetCents = monthlyBudgetTargetCents;
        if (completeOnboarding && OnboardingCompletedAt is null)
        {
            OnboardingCompletedAt = now;
        }
    }
}

/// <summary>A new account exists. Its first consumer sends the confirmation email after the commit.</summary>
public sealed record UserRegistered(Guid UserId) : IDomainEvent;
