using BudgetTracker.Application.Abstractions.Persistence;
using BudgetTracker.Domain.Categories;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.Profiles;
using BudgetTracker.Domain.Recurring;
using BudgetTracker.Domain.Transactions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BudgetTracker.Infrastructure.Persistence.Configurations;

internal sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public const int MaxNameLength = 50;

    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder.ToTable("categories", t => t.HasCheckConstraint("ck_categories_system_has_no_household", "(is_system AND household_id IS NULL) OR (NOT is_system AND household_id IS NOT NULL)"));
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Name).HasMaxLength(MaxNameLength).IsRequired();
        builder.Property(c => c.ColorHex).HasMaxLength(7).IsRequired();
        builder.Property(c => c.Icon).HasMaxLength(50);
        builder.Ignore(c => c.DomainEvents);

        builder.HasOne<Household>().WithMany().HasForeignKey(c => c.HouseholdId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(c => new { c.HouseholdId, c.Name }).IsUnique().HasDatabaseName(ConstraintErrors.CategoryName);
        builder.HasIndex(c => new { c.CreatedAt, c.Id });

        builder.HasData(SystemCategories.All);
    }
}

internal sealed class TransactionConfiguration : IEntityTypeConfiguration<Transaction>
{
    public void Configure(EntityTypeBuilder<Transaction> builder)
    {
        builder.ToTable("transactions", t =>
        {
            t.HasCheckConstraint("ck_transactions_amount_positive", "amount_cents > 0");
            t.HasCheckConstraint("ck_transactions_type", LowercaseEnumConverter<TransactionType>.CheckIn("type"));
        });
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Type).HasConversion(new LowercaseEnumConverter<TransactionType>()).HasMaxLength(10);
        builder.Property(x => x.Note).HasMaxLength(Transaction.MaxNoteLength);
        builder.Property(x => x.Version).IsConcurrencyToken();
        builder.Ignore(x => x.DomainEvents);

        builder.HasOne<Household>().WithMany().HasForeignKey(x => x.HouseholdId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Category>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.SetNull);
        // Authors are never cascade-deleted with anything; a deleted profile only clears the stamp.
        builder.HasOne<UserProfile>().WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<UserProfile>().WithMany().HasForeignKey(x => x.UpdatedBy).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<RecurringTransaction>().WithMany().HasForeignKey(x => x.RecurringTransactionId).OnDelete(DeleteBehavior.SetNull);

        // First-writer-wins for auto-posting: one transaction per (template, date).
        builder.HasIndex(x => new { x.RecurringTransactionId, x.TransactionDate })
            .IsUnique()
            .HasDatabaseName(ConstraintErrors.TransactionPerOccurrence);
        builder.HasIndex(x => new { x.HouseholdId, x.TransactionDate, x.Id }).IsDescending(false, true, true);
    }
}

internal sealed class RecurringTransactionConfiguration : IEntityTypeConfiguration<RecurringTransaction>
{
    public void Configure(EntityTypeBuilder<RecurringTransaction> builder)
    {
        builder.ToTable("recurring_transactions", t =>
        {
            t.HasCheckConstraint("ck_recurring_amount_positive", "amount_cents > 0");
            t.HasCheckConstraint("ck_recurring_kind", LowercaseEnumConverter<RecurringKind>.CheckIn("kind"));
            t.HasCheckConstraint("ck_recurring_frequency", LowercaseEnumConverter<RecurringFrequency>.CheckIn("frequency"));
            t.HasCheckConstraint("ck_recurring_rule_iff_monthly", "(frequency = 'monthly') = (monthly_rule_type IS NOT NULL)");
            t.HasCheckConstraint(
                "ck_recurring_rule_shape",
                "monthly_rule_type IS NULL " +
                "OR (monthly_rule_type = 'day-of-month' AND monthly_day BETWEEN 1 AND 28 AND monthly_weekday IS NULL AND monthly_nth IS NULL) " +
                "OR (monthly_rule_type = 'nth-weekday' AND monthly_day IS NULL AND monthly_weekday BETWEEN 0 AND 6 AND monthly_nth IN (1, 2, 3, 4, -1))");
        });
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Name).HasMaxLength(RecurringTransaction.MaxNameLength).IsRequired();
        builder.Property(x => x.Kind).HasConversion(new LowercaseEnumConverter<RecurringKind>()).HasMaxLength(10);
        builder.Property(x => x.Frequency).HasConversion(new LowercaseEnumConverter<RecurringFrequency>()).HasMaxLength(15);
        builder.Property(x => x.MonthlyRuleType).HasMaxLength(15);
        builder.Ignore(x => x.MonthlyRule);
        builder.Ignore(x => x.Schedule);
        builder.Ignore(x => x.DomainEvents);

        builder.HasOne<Household>().WithMany().HasForeignKey(x => x.HouseholdId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<UserProfile>().WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.SetNull);
        // Deleting a category a template uses is refused by the API; this keeps the database honest too.
        builder.HasOne<Category>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.HouseholdId, x.Active });
    }
}

internal sealed class RecurringOccurrenceConfiguration : IEntityTypeConfiguration<RecurringOccurrence>
{
    public void Configure(EntityTypeBuilder<RecurringOccurrence> builder)
    {
        builder.ToTable("recurring_transaction_occurrences", t =>
            t.HasCheckConstraint("ck_occurrences_status", LowercaseEnumConverter<OccurrenceStatus>.CheckIn("status")));
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Status).HasConversion(new LowercaseEnumConverter<OccurrenceStatus>()).HasMaxLength(10);
        builder.Ignore(x => x.DomainEvents);

        builder.HasOne<RecurringTransaction>().WithMany().HasForeignKey(x => x.RecurringTransactionId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Transaction>().WithMany().HasForeignKey(x => x.TransactionId).OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(x => new { x.RecurringTransactionId, x.OccurrenceDate })
            .IsUnique()
            .HasDatabaseName(ConstraintErrors.OccurrencePerDate);
        builder.HasIndex(x => x.TransactionId);
    }
}
