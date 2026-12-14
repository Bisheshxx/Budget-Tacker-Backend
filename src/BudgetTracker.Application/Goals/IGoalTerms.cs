namespace BudgetTracker.Application.Goals;

/// <summary>The editable terms, shared by create and update.</summary>
public interface IGoalTerms
{
    int LimitCents { get; }

    string RewardName { get; }

    int RewardCents { get; }
}
