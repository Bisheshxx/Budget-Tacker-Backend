using BudgetTracker.Domain.SharedKernel;

namespace BudgetTracker.Domain.Recurring;

/// <summary>
/// A recurring template (rent, a paycheck...). Category is required; a monthly rule exists iff the frequency is
/// monthly; for nth-weekday rules the first due date is derived from "today", never trusted from the client.
/// Templates are deactivated rather than deleted once they have history.
/// </summary>
public sealed class RecurringTransaction : AggregateRoot<Guid>
{
    public const int MaxNameLength = 60;

    private RecurringTransaction()
    {
    }

    private RecurringTransaction(Guid id, Guid householdId, Guid createdBy, DateTimeOffset now)
        : base(id)
    {
        HouseholdId = householdId;
        CreatedBy = createdBy;
        CreatedAt = now;
        Active = true;
    }

    public Guid HouseholdId { get; private set; }

    /// <summary>Who set it up. Null only if that person's profile was deleted.</summary>
    public Guid? CreatedBy { get; private set; }

    public Guid CategoryId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public int AmountCents { get; private set; }

    public RecurringKind Kind { get; private set; }

    public RecurringFrequency Frequency { get; private set; }

    // The monthly rule is stored as plain columns (EF maps these; the domain reads MonthlyRule).
    public string? MonthlyRuleType { get; private set; }

    public int? MonthlyDay { get; private set; }

    public int? MonthlyWeekday { get; private set; }

    public int? MonthlyNth { get; private set; }

    public DateOnly FirstDueDate { get; private set; }

    public bool Active { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? DeactivatedAt { get; private set; }

    public MonthlyRule? MonthlyRule => ToRule(MonthlyRuleType, MonthlyDay, MonthlyWeekday, MonthlyNth);

    public RecurrenceSchedule Schedule => new(Frequency, MonthlyRule, FirstDueDate);

    public static MonthlyRule? ToRule(string? type, int? day, int? weekday, int? nth) => type switch
    {
        MonthlyRule.DayOfMonthType when day is not null => new MonthlyRule.DayOfMonth(day.Value),
        MonthlyRule.NthWeekdayType when weekday is not null && nth is not null => new MonthlyRule.NthWeekday((DayOfWeek)weekday.Value, nth.Value),
        _ => null,
    };

    public static Result<RecurringTransaction> Create(
        Guid id,
        Guid householdId,
        Guid creator,
        TemplateFields fields,
        DateOnly today,
        DateTimeOffset now)
    {
        var template = new RecurringTransaction(id, householdId, creator, now);
        var applied = template.Apply(fields, today);
        return applied.IsFailure ? applied.Error : template;
    }

    /// <summary>Changes only future occurrences; posted entries keep their own amount.</summary>
    public Result Update(TemplateFields fields, DateOnly today) => Apply(fields, today);

    /// <summary>Stops posting at once; history stays. Idempotent.</summary>
    public void Deactivate(DateTimeOffset now)
    {
        if (!Active)
        {
            return;
        }

        Active = false;
        DeactivatedAt = now;
    }

    private Result Apply(TemplateFields f, DateOnly today)
    {
        if ((f.Frequency == RecurringFrequency.Monthly) != (f.MonthlyRule is not null))
        {
            return Result.Failure(RecurringErrors.RuleMismatch);
        }

        if (f.MonthlyRule is { IsValid: false })
        {
            return Result.Failure(RecurringErrors.Invalid("monthlyRule", "That monthly rule is not valid."));
        }

        if (f.AmountCents <= 0)
        {
            return Result.Failure(RecurringErrors.Invalid("amountCents", "The amount must be more than zero."));
        }

        CategoryId = f.CategoryId;
        Name = f.Name.Trim();
        AmountCents = f.AmountCents;
        Kind = f.Kind;
        Frequency = f.Frequency;
        (MonthlyRuleType, MonthlyDay, MonthlyWeekday, MonthlyNth) = f.MonthlyRule switch
        {
            MonthlyRule.DayOfMonth d => (MonthlyRule.DayOfMonthType, d.Day, (int?)null, (int?)null),
            MonthlyRule.NthWeekday n => (MonthlyRule.NthWeekdayType, null, (int)n.Weekday, n.Nth),
            _ => ((string?)null, (int?)null, (int?)null, (int?)null),
        };
        FirstDueDate = f.MonthlyRule is MonthlyRule.NthWeekday nth
            ? RecurrenceCalculator.DeriveNthWeekdayFirstDueDate(nth, today)
            : f.FirstDueDate;

        Raise(new RecurringScheduleChanged(HouseholdId));
        return Result.Success();
    }
}

/// <summary>The fields a create or update writes.</summary>
public sealed record TemplateFields(
    Guid CategoryId,
    string Name,
    int AmountCents,
    RecurringKind Kind,
    RecurringFrequency Frequency,
    MonthlyRule? MonthlyRule,
    DateOnly FirstDueDate);

/// <summary>A template was created or edited; its household is reconciled after the commit so anything due posts now.</summary>
public sealed record RecurringScheduleChanged(Guid HouseholdId) : IDomainEvent;
