using BudgetTracker.Domain.Goals;
using Xunit;

namespace BudgetTracker.UnitTests.Domain.Goals;

public class GoalTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 0, 0, 0, TimeSpan.Zero);
    private static readonly GoalWindow Week = new(new DateOnly(2026, 12, 1), new DateOnly(2027, 1, 1));

    private static Goal New(int limit = 60_000, int reward = 2_000, string name = "  Beer ") =>
        Goal.Create(Guid.NewGuid(), Guid.NewGuid(), GoalCadence.Monthly, Week, limit, name, reward, Now);

    [Theory]
    [InlineData(58_000, true)]   // exactly the reward to spare
    [InlineData(10_000, true)]
    [InlineData(58_001, false)]  // one cent short of the reward
    [InlineData(70_000, false)]
    public void Met_means_spending_leaves_at_least_the_reward(long spent, bool met) =>
        Assert.Equal(met, New().IsMet(spent));

    [Fact]
    public void A_zero_reward_is_met_at_the_limit() => Assert.True(New(reward: 0).IsMet(60_000));

    [Fact]
    public void Status_is_active_until_the_window_ends_then_met_or_missed()
    {
        var goal = New();

        Assert.Equal(GoalStatus.Active, goal.StatusOn(new DateOnly(2026, 12, 31), 99_999));
        Assert.Equal(GoalStatus.Met, goal.StatusOn(new DateOnly(2027, 1, 1), 1_000));
        Assert.Equal(GoalStatus.Missed, goal.StatusOn(new DateOnly(2027, 1, 1), 59_000));
    }

    [Fact]
    public void Create_trims_the_reward_name_and_stamps_times()
    {
        var goal = New();

        Assert.Equal("Beer", goal.RewardName);
        Assert.Equal(Now, goal.CreatedAt);
        Assert.Equal(Now, goal.UpdatedAt);
        Assert.Null(goal.CelebratedAt);
    }

    [Fact]
    public void Update_changes_the_terms_but_keeps_the_window_and_stamps()
    {
        var goal = New();
        goal.MarkCelebrated(Now);

        goal.Update(90_000, " Headphones", 15_000, Now.AddDays(1));

        Assert.Equal((90_000, "Headphones", 15_000), (goal.LimitCents, goal.RewardName, goal.RewardCents));
        Assert.Equal(Week, goal.Window);
        Assert.Equal(Now, goal.CelebratedAt);
        Assert.Equal(Now.AddDays(1), goal.UpdatedAt);
    }

    [Fact]
    public void Celebrating_twice_keeps_the_first_stamp()
    {
        var goal = New();
        goal.MarkCelebrated(Now);
        goal.MarkCelebrated(Now.AddDays(3));

        Assert.Equal(Now, goal.CelebratedAt);
    }
}
