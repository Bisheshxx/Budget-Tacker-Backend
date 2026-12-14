using BudgetTracker.Application.Abstractions.Persistence;
using BudgetTracker.Domain.Goals;
using BudgetTracker.Domain.Profiles;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BudgetTracker.Infrastructure.Persistence.Configurations;

internal sealed class GoalConfiguration : IEntityTypeConfiguration<Goal>
{
    public void Configure(EntityTypeBuilder<Goal> builder)
    {
        builder.ToTable("goals", t =>
        {
            t.HasCheckConstraint("ck_goals_cadence", LowercaseEnumConverter<GoalCadence>.CheckIn("cadence"));
            t.HasCheckConstraint("ck_goals_amounts", "limit_cents > 0 AND reward_cents >= 0 AND reward_cents < limit_cents");
            t.HasCheckConstraint("ck_goals_window", "window_end > window_start");
        });
        builder.HasKey(g => g.Id);
        builder.Property(g => g.Id).ValueGeneratedNever();
        builder.Property(g => g.Cadence).HasConversion(new LowercaseEnumConverter<GoalCadence>()).HasMaxLength(15);
        builder.Property(g => g.RewardName).HasMaxLength(Goal.MaxRewardNameLength).IsRequired();
        builder.Ignore(g => g.Window);
        builder.Ignore(g => g.DomainEvents);

        // A goal belongs to its user; deleting the account deletes their goals.
        builder.HasOne<UserProfile>().WithMany().HasForeignKey(g => g.UserId).OnDelete(DeleteBehavior.Cascade);

        // One goal per cadence per window ("only one at a time"), and the history list's keyset.
        builder.HasIndex(g => new { g.UserId, g.Cadence, g.WindowStart }).IsUnique().HasDatabaseName(ConstraintErrors.GoalPerWindow);
        builder.HasIndex(g => new { g.UserId, g.WindowStart, g.Id }).IsDescending(false, true, true);

        // The email sweep looks for recently ended, unsent goals.
        builder.HasIndex(g => g.WindowEnd).HasFilter("notified_at IS NULL");
    }
}
