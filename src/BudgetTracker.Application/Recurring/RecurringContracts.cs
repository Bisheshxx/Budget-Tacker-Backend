using System.Text.Json.Serialization;
using BudgetTracker.Application.Transactions;
using BudgetTracker.Domain.Recurring;
using BudgetTracker.Domain.SharedKernel;
using BudgetTracker.Domain.Transactions;

namespace BudgetTracker.Application.Recurring;

/// <summary>
/// The monthly rule on the wire, a tagged union on <c>type</c>:
/// <c>{ type: "day-of-month", day }</c> or <c>{ type: "nth-weekday", weekday (0 = Sunday), nth (1..4 or -1) }</c>.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(DayOfMonthRule), MonthlyRule.DayOfMonthType)]
[JsonDerivedType(typeof(NthWeekdayRule), MonthlyRule.NthWeekdayType)]
public abstract record MonthlyRuleDto
{
    internal abstract MonthlyRule ToDomain();

    internal static MonthlyRuleDto? From(MonthlyRule? rule) => rule switch
    {
        MonthlyRule.DayOfMonth d => new DayOfMonthRule(d.Day),
        MonthlyRule.NthWeekday n => new NthWeekdayRule((int)n.Weekday, n.Nth),
        _ => null,
    };
}

public sealed record DayOfMonthRule(int Day) : MonthlyRuleDto
{
    internal override MonthlyRule ToDomain() => new MonthlyRule.DayOfMonth(Day);
}

public sealed record NthWeekdayRule(int Weekday, int Nth) : MonthlyRuleDto
{
    internal override MonthlyRule ToDomain() => new MonthlyRule.NthWeekday((DayOfWeek)Weekday, Nth);
}

/// <summary>A template on the wire (<c>createdBy</c> is the port's old <c>userId</c>).</summary>
public sealed record RecurringTransactionResponse(
    Guid Id,
    Guid HouseholdId,
    Guid? CreatedBy,
    Guid CategoryId,
    string Name,
    int AmountCents,
    RecurringKind Kind,
    RecurringFrequency Frequency,
    MonthlyRuleDto? MonthlyRule,
    DateOnly FirstDueDate,
    bool Active,
    DateTimeOffset CreatedAt,
    DateTimeOffset? DeactivatedAt)
{
    internal static RecurringTransactionResponse From(RecurringTransaction r) => From(RecurringRow.Of(r));

    internal static RecurringTransactionResponse From(RecurringRow r) => new(
        r.Id,
        r.HouseholdId,
        r.CreatedBy,
        r.CategoryId,
        r.Name,
        r.AmountCents,
        r.Kind,
        r.Frequency,
        MonthlyRuleDto.From(RecurringTransaction.ToRule(r.MonthlyRuleType, r.MonthlyDay, r.MonthlyWeekday, r.MonthlyNth)),
        r.FirstDueDate,
        r.Active,
        r.CreatedAt,
        r.DeactivatedAt);
}

/// <summary>The template's columns, projected by queries (which never load aggregates) and mapped in memory.</summary>
public sealed record RecurringRow(
    Guid Id,
    Guid HouseholdId,
    Guid? CreatedBy,
    Guid CategoryId,
    string Name,
    int AmountCents,
    RecurringKind Kind,
    RecurringFrequency Frequency,
    string? MonthlyRuleType,
    int? MonthlyDay,
    int? MonthlyWeekday,
    int? MonthlyNth,
    DateOnly FirstDueDate,
    bool Active,
    DateTimeOffset CreatedAt,
    DateTimeOffset? DeactivatedAt)
{
    internal static RecurringRow Of(RecurringTransaction r) => new(
        r.Id, r.HouseholdId, r.CreatedBy, r.CategoryId, r.Name, r.AmountCents, r.Kind, r.Frequency,
        r.MonthlyRuleType, r.MonthlyDay, r.MonthlyWeekday, r.MonthlyNth, r.FirstDueDate, r.Active, r.CreatedAt, r.DeactivatedAt);

    internal RecurrenceSchedule Schedule =>
        new(Frequency, RecurringTransaction.ToRule(MonthlyRuleType, MonthlyDay, MonthlyWeekday, MonthlyNth), FirstDueDate);
}

internal static class RecurringReads
{
    public static IQueryable<RecurringRow> ToRows(this IQueryable<RecurringTransaction> rows) =>
        rows.Select(r => new RecurringRow(
            r.Id, r.HouseholdId, r.CreatedBy, r.CategoryId, r.Name, r.AmountCents, r.Kind, r.Frequency,
            r.MonthlyRuleType, r.MonthlyDay, r.MonthlyWeekday, r.MonthlyNth, r.FirstDueDate, r.Active, r.CreatedAt, r.DeactivatedAt));
}

public sealed record RecurringOccurrenceResponse(
    Guid Id,
    Guid RecurringTransactionId,
    DateOnly OccurrenceDate,
    OccurrenceStatus Status,
    Guid? TransactionId,
    DateTimeOffset CreatedAt)
{
    internal static RecurringOccurrenceResponse From(RecurringOccurrence o) =>
        new(o.Id, o.RecurringTransactionId, o.OccurrenceDate, o.Status, o.TransactionId, o.CreatedAt);
}

public sealed record RecentlyPostedItem(
    RecurringOccurrenceResponse Occurrence,
    RecurringTransactionResponse RecurringTransaction,
    TransactionResponse Transaction);

public sealed record ConfirmedHistoryResponse(bool HasConfirmedHistory);

public sealed record ReconcileResponse(int Posted, int SkippedAsDuplicate);

public static class RecurringRequestErrors
{
    public const int MaxIds = 200;

    public static Error TooManyIds { get; } =
        Error.Validation("request.too-many-ids", $"Ask for at most {MaxIds} recurring transactions at a time.");
}

// ---- posting port -----------------------------------------------------------------

/// <summary>One Due occurrence to post, already shaped as its transaction (note rule applied).</summary>
public sealed record OccurrencePost(
    Guid TemplateId,
    Guid HouseholdId,
    Guid CategoryId,
    TransactionType Type,
    int AmountCents,
    string? Note,
    DateOnly Date);

public enum PostOutcome
{
    /// <summary>This call wrote the transaction and its confirmed occurrence.</summary>
    Posted,

    /// <summary>Someone else already posted it; nothing new was written.</summary>
    AlreadyPosted,

    /// <summary>It was resolved another way (skipped or undone) in the meantime; nothing was written.</summary>
    ResolvedElsewhere,
}

/// <summary>
/// Posts one occurrence idempotently in its own database transaction: the two raw <c>INSERT ... ON CONFLICT DO
/// NOTHING</c> writes behind the unique <c>(template, date)</c> indexes. The only raw SQL in the application.
/// </summary>
public interface IOccurrencePoster
{
    Task<PostOutcome> PostAsync(OccurrencePost post, CancellationToken cancellationToken);

    /// <summary>The households with at least one active template: what the worker sweeps.</summary>
    Task<IReadOnlyList<Guid>> HouseholdsWithActiveTemplatesAsync(CancellationToken cancellationToken);
}
