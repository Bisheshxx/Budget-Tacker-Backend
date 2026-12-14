using BudgetTracker.Domain.Goals;
using FluentValidation;

namespace BudgetTracker.Application.Goals;

internal static class GoalValidation
{
    /// <summary>Each goal is checked on its own. Whether a user's goals fit together is never checked (ADR 0015).</summary>
    public static void AddTermRules<T>(this AbstractValidator<T> validator)
        where T : IGoalTerms
    {
        validator.RuleFor(x => x.LimitCents).GreaterThan(0).WithMessage("Enter a limit above zero.");
        validator.RuleFor(x => x.RewardCents).GreaterThanOrEqualTo(0).WithMessage("The reward can't be negative.");
        validator.RuleFor(x => x.RewardCents).LessThan(x => x.LimitCents).WithMessage("The reward must cost less than the limit.");
        validator.RuleFor(x => x.RewardName).Must(n => !string.IsNullOrWhiteSpace(n)).WithMessage("Name your reward.")
            .MaximumLength(Goal.MaxRewardNameLength);
    }
}
