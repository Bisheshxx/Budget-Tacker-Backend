using BudgetTracker.Application.Abstractions.Persistence;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.Profiles;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BudgetTracker.Infrastructure.Persistence.Configurations;

internal sealed class HouseholdConfiguration : IEntityTypeConfiguration<Household>
{
    public void Configure(EntityTypeBuilder<Household> builder)
    {
        builder.ToTable("households", t => t.HasCheckConstraint("ck_households_period_start_day", "period_start_day BETWEEN 1 AND 28"));
        builder.HasKey(h => h.Id);
        builder.Property(h => h.Id).ValueGeneratedNever();

        builder.ComplexProperty(h => h.Settings, settings =>
        {
            settings.Property(s => s.Name).HasColumnName("name").HasMaxLength(80).IsRequired();
            settings.Property(s => s.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
            settings.Property(s => s.PeriodStartDay).HasColumnName("period_start_day");
            settings.Property(s => s.TimeZone).HasColumnName("time_zone").HasMaxLength(64).IsRequired();
            settings.ComplexProperty(s => s.Permissions, p =>
            {
                p.Property(x => x.ContributorsCanEditOthers).HasColumnName("contributors_can_edit_others");
                p.Property(x => x.ContributorsCanDeleteOthers).HasColumnName("contributors_can_delete_others");
                p.Property(x => x.ContributorsCanManageCategories).HasColumnName("contributors_can_manage_categories");
                p.Property(x => x.ContributorsCanInvite).HasColumnName("contributors_can_invite");
            });
        });

        // A user has exactly one Personal household.
        builder.HasIndex(h => h.PersonalOwnerId).IsUnique();
        builder.HasOne<UserProfile>().WithMany().HasForeignKey(h => h.PersonalOwnerId).OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(h => h.Members).WithOne().HasForeignKey(m => m.HouseholdId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(h => h.Members).HasField("_members").UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasMany(h => h.Invites).WithOne().HasForeignKey(i => i.HouseholdId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(h => h.Invites).HasField("_invites").UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Ignore(h => h.DomainEvents);
    }
}

internal sealed class HouseholdMemberConfiguration : IEntityTypeConfiguration<HouseholdMember>
{
    public void Configure(EntityTypeBuilder<HouseholdMember> builder)
    {
        builder.ToTable("household_members", t => t.HasCheckConstraint("ck_household_members_role", LowercaseEnumConverter<HouseholdRole>.CheckIn("role")));
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.Role).HasConversion(new LowercaseEnumConverter<HouseholdRole>()).HasMaxLength(20);
        builder.Ignore(m => m.IsActive);

        builder.HasOne<UserProfile>().WithMany().HasForeignKey(m => m.ProfileId).OnDelete(DeleteBehavior.Cascade);

        // One active membership per person per household. (One active Admin is an exclusion constraint in the
        // migration: it must be deferrable so a transfer can swap roles inside one transaction.)
        builder.HasIndex(m => new { m.HouseholdId, m.ProfileId })
            .IsUnique()
            .HasFilter("left_at IS NULL")
            .HasDatabaseName(ConstraintErrors.ActiveMembership);
        builder.HasIndex(m => m.ProfileId);
    }
}

internal sealed class HouseholdInviteConfiguration : IEntityTypeConfiguration<HouseholdInvite>
{
    public void Configure(EntityTypeBuilder<HouseholdInvite> builder)
    {
        builder.ToTable("household_invites");
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).ValueGeneratedNever();
        builder.Property(i => i.TokenHash).HasMaxLength(64).IsRequired();
        builder.HasIndex(i => i.TokenHash).IsUnique();
        builder.HasOne<UserProfile>().WithMany().HasForeignKey(i => i.CreatedBy).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<UserProfile>().WithMany().HasForeignKey(i => i.UsedBy).OnDelete(DeleteBehavior.SetNull);
    }
}

internal sealed class UserProfileConfiguration : IEntityTypeConfiguration<UserProfile>
{
    public void Configure(EntityTypeBuilder<UserProfile> builder)
    {
        builder.ToTable("user_profiles");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.DisplayName).HasMaxLength(80);
        builder.Property(p => p.Email).HasMaxLength(256);
        builder.Property(p => p.AvatarUrl).HasMaxLength(2048);
        builder.Property(p => p.GoalEmailsEnabled).HasDefaultValue(false);
        builder.Ignore(p => p.DomainEvents);

        // Profile id equals the login's user id (Q6).
        builder.HasOne<Identity.AppUser>().WithOne().HasForeignKey<UserProfile>(p => p.Id).OnDelete(DeleteBehavior.Cascade);
    }
}
