using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Abstractions.Authorization;
using BudgetTracker.Application.Abstractions.Behaviors;
using BudgetTracker.Application.Abstractions.Persistence;
using BudgetTracker.Application.Transactions;
using BudgetTracker.Domain.Categories;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.Recurring;
using BudgetTracker.Domain.SharedKernel;
using BudgetTracker.Domain.Transactions;
using FluentValidation;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace BudgetTracker.Application.Recurring;

/// <summary>The editable fields, shared by create and update.</summary>
public interface IRecurringFields
{
    Guid CategoryId { get; }

    string Name { get; }

    int AmountCents { get; }

    RecurringKind Kind { get; }

    RecurringFrequency Frequency { get; }

    MonthlyRuleDto? MonthlyRule { get; }

    DateOnly FirstDueDate { get; }
}

internal static class RecurringValidation
{
    private static readonly int[] ValidNth = [1, 2, 3, 4, -1];

    public static void AddFieldRules<T>(this AbstractValidator<T> validator)
        where T : IRecurringFields
    {
        validator.RuleFor(x => x.CategoryId).NotEmpty().WithMessage("Choose a category.");
        validator.RuleFor(x => x.Name).Must(n => !string.IsNullOrWhiteSpace(n)).WithMessage("Enter a name.")
            .MaximumLength(RecurringTransaction.MaxNameLength);
        validator.RuleFor(x => x.AmountCents).GreaterThan(0).WithMessage("The amount must be more than zero.");
        validator.RuleFor(x => x.Kind).IsInEnum();
        validator.RuleFor(x => x.Frequency).IsInEnum();
        validator.RuleFor(x => x.FirstDueDate).NotEqual(default(DateOnly)).WithMessage("Choose the first due date.")
            .When(x => x.MonthlyRule is not NthWeekdayRule);
        validator.RuleFor(x => ((DayOfMonthRule)x.MonthlyRule!).Day).InclusiveBetween(1, 28)
            .OverridePropertyName("monthlyRule.day")
            .When(x => x.MonthlyRule is DayOfMonthRule);
        validator.RuleFor(x => ((NthWeekdayRule)x.MonthlyRule!).Weekday).InclusiveBetween(0, 6)
            .OverridePropertyName("monthlyRule.weekday")
            .When(x => x.MonthlyRule is NthWeekdayRule);
        validator.RuleFor(x => ((NthWeekdayRule)x.MonthlyRule!).Nth).Must(n => ValidNth.Contains(n))
            .WithMessage("Use 1, 2, 3, 4, or -1 for the last one.")
            .OverridePropertyName("monthlyRule.nth")
            .When(x => x.MonthlyRule is NthWeekdayRule);
    }

    public static TemplateFields ToFields(this IRecurringFields f) =>
        new(f.CategoryId, f.Name, f.AmountCents, f.Kind, f.Frequency, f.MonthlyRule?.ToDomain(), f.FirstDueDate);

    public static async Task<bool> CategoryUsableAsync(ICategoryRepository categories, Guid categoryId, Guid householdId, CancellationToken cancellationToken) =>
        (await categories.GetAsync(categoryId, cancellationToken))?.IsAvailableTo(householdId) == true;
}

internal static class TemplateAccess
{
    /// <summary>The template and the caller's membership in its household; invisible templates are a 404.</summary>
    public static async Task<(RecurringTransaction? Template, Membership? Membership)> FindAsync(
        IRecurringTransactionRepository templates,
        IHouseholdAccess access,
        Guid id,
        CancellationToken cancellationToken)
    {
        var template = await templates.GetAsync(id, cancellationToken);
        var membership = template is null ? null : await access.FindAsync(template.HouseholdId, cancellationToken);
        return membership is null ? (null, null) : (template, membership);
    }
}

// ---- list -------------------------------------------------------------------

/// <summary>All templates (active first) or only active ones, oldest-created first.</summary>
public sealed record ListRecurringQuery(Guid HouseholdId, bool? Active) : IQuery<Result<IReadOnlyList<RecurringTransactionResponse>>>;

internal sealed class ListRecurringHandler(IReadDb db) : IQueryHandler<ListRecurringQuery, Result<IReadOnlyList<RecurringTransactionResponse>>>
{
    public async ValueTask<Result<IReadOnlyList<RecurringTransactionResponse>>> Handle(ListRecurringQuery query, CancellationToken cancellationToken)
    {
        var rows = db.RecurringTransactions.Where(r => r.HouseholdId == query.HouseholdId);
        if (query.Active is { } active)
        {
            rows = rows.Where(r => r.Active == active);
        }

        var list = await rows
            .OrderByDescending(r => r.Active)
            .ThenBy(r => r.CreatedAt)
            .ThenBy(r => r.Id)
            .ToRows()
            .ToListAsync(cancellationToken);
        return list.Select(RecurringTransactionResponse.From).ToList();
    }
}

// ---- create -----------------------------------------------------------------

/// <summary>Any member. For nth-weekday rules the server derives the first due date. Reconciles inline after commit.</summary>
public sealed record CreateRecurringCommand(
    Guid HouseholdId,
    Guid CategoryId,
    string Name,
    int AmountCents,
    RecurringKind Kind,
    RecurringFrequency Frequency,
    MonthlyRuleDto? MonthlyRule,
    DateOnly FirstDueDate) : ICommand<Result<RecurringTransactionResponse>>, IRecurringFields;

internal sealed class CreateRecurringValidator : AbstractValidator<CreateRecurringCommand>
{
    public CreateRecurringValidator() => this.AddFieldRules();
}

internal sealed class CreateRecurringHandler(
    IRecurringTransactionRepository templates,
    ICategoryRepository categories,
    IHouseholdAccess access,
    ICurrentUser user,
    TimeProvider clock) : ICommandHandler<CreateRecurringCommand, Result<RecurringTransactionResponse>>
{
    public async ValueTask<Result<RecurringTransactionResponse>> Handle(CreateRecurringCommand command, CancellationToken cancellationToken)
    {
        var membership = await access.FindAsync(command.HouseholdId, cancellationToken);
        if (membership is null)
        {
            return HouseholdErrors.NotAMember;
        }

        if (!await RecurringValidation.CategoryUsableAsync(categories, command.CategoryId, command.HouseholdId, cancellationToken))
        {
            return RecurringErrors.CategoryUnavailable;
        }

        var now = clock.GetUtcNow();
        var created = RecurringTransaction.Create(
            Guid.CreateVersion7(),
            command.HouseholdId,
            user.Id,
            command.ToFields(),
            HouseholdCalendar.Today(now, membership.TimeZone),
            now);
        if (created.IsFailure)
        {
            return created.Error;
        }

        templates.Add(created.Value);
        return RecurringTransactionResponse.From(created.Value);
    }
}

// ---- update -----------------------------------------------------------------

/// <summary>Creator, Admin, or the edit toggle. Only future occurrences change. Reconciles inline after commit.</summary>
public sealed record UpdateRecurringCommand(
    Guid RecurringId,
    Guid CategoryId,
    string Name,
    int AmountCents,
    RecurringKind Kind,
    RecurringFrequency Frequency,
    MonthlyRuleDto? MonthlyRule,
    DateOnly FirstDueDate) : ICommand<Result<RecurringTransactionResponse>>, IRecurringFields;

internal sealed class UpdateRecurringValidator : AbstractValidator<UpdateRecurringCommand>
{
    public UpdateRecurringValidator() => this.AddFieldRules();
}

internal sealed class UpdateRecurringHandler(
    IRecurringTransactionRepository templates,
    ICategoryRepository categories,
    IHouseholdAccess access,
    ICurrentUser user,
    TimeProvider clock) : ICommandHandler<UpdateRecurringCommand, Result<RecurringTransactionResponse>>
{
    public async ValueTask<Result<RecurringTransactionResponse>> Handle(UpdateRecurringCommand command, CancellationToken cancellationToken)
    {
        var (template, membership) = await TemplateAccess.FindAsync(templates, access, command.RecurringId, cancellationToken);
        if (template is null || membership is null)
        {
            return RecurringErrors.NotFound;
        }

        if (!HouseholdPolicy.CanChangeTemplate(membership.Role, membership.Permissions, user.Id, template.CreatedBy))
        {
            return RecurringErrors.EditNotAllowed;
        }

        if (!await RecurringValidation.CategoryUsableAsync(categories, command.CategoryId, template.HouseholdId, cancellationToken))
        {
            return RecurringErrors.CategoryUnavailable;
        }

        var updated = template.Update(command.ToFields(), HouseholdCalendar.Today(clock.GetUtcNow(), membership.TimeZone));
        return updated.IsFailure ? updated.Error : RecurringTransactionResponse.From(template);
    }
}

// ---- deactivate -------------------------------------------------------------

/// <summary>Creator, Admin, or the edit toggle. Idempotent; history stays.</summary>
public sealed record DeactivateRecurringCommand(Guid RecurringId) : ICommand<Result<RecurringTransactionResponse>>;

internal sealed class DeactivateRecurringHandler(
    IRecurringTransactionRepository templates,
    IHouseholdAccess access,
    ICurrentUser user,
    TimeProvider clock) : ICommandHandler<DeactivateRecurringCommand, Result<RecurringTransactionResponse>>
{
    public async ValueTask<Result<RecurringTransactionResponse>> Handle(DeactivateRecurringCommand command, CancellationToken cancellationToken)
    {
        var (template, membership) = await TemplateAccess.FindAsync(templates, access, command.RecurringId, cancellationToken);
        if (template is null || membership is null)
        {
            return RecurringErrors.NotFound;
        }

        if (!HouseholdPolicy.CanChangeTemplate(membership.Role, membership.Permissions, user.Id, template.CreatedBy))
        {
            return RecurringErrors.EditNotAllowed;
        }

        template.Deactivate(clock.GetUtcNow());
        return RecurringTransactionResponse.From(template);
    }
}

// ---- delete -----------------------------------------------------------------

/// <summary>Creator, Admin, or the delete toggle. Posted transactions survive, unlinked.</summary>
public sealed record DeleteRecurringCommand(Guid RecurringId) : ICommand<Result>;

internal sealed class DeleteRecurringHandler(IRecurringTransactionRepository templates, IHouseholdAccess access, ICurrentUser user)
    : ICommandHandler<DeleteRecurringCommand, Result>
{
    public async ValueTask<Result> Handle(DeleteRecurringCommand command, CancellationToken cancellationToken)
    {
        var (template, membership) = await TemplateAccess.FindAsync(templates, access, command.RecurringId, cancellationToken);
        if (template is null || membership is null)
        {
            return Result.Failure(RecurringErrors.NotFound);
        }

        if (!HouseholdPolicy.CanDeleteTemplate(membership.Role, membership.Permissions, user.Id, template.CreatedBy))
        {
            return Result.Failure(RecurringErrors.DeleteNotAllowed);
        }

        await templates.RemoveAsync(template, cancellationToken);
        return Result.Success();
    }
}

// ---- confirmed history --------------------------------------------------------

/// <summary>Whether the template ever posted; drives the delete dialog's wording.</summary>
public sealed record GetConfirmedHistoryQuery(Guid RecurringId) : IQuery<Result<ConfirmedHistoryResponse>>;

internal sealed class GetConfirmedHistoryHandler(IReadDb db, IHouseholdAccess access)
    : IQueryHandler<GetConfirmedHistoryQuery, Result<ConfirmedHistoryResponse>>
{
    public async ValueTask<Result<ConfirmedHistoryResponse>> Handle(GetConfirmedHistoryQuery query, CancellationToken cancellationToken)
    {
        var householdId = await db.RecurringTransactions
            .Where(r => r.Id == query.RecurringId)
            .Select(r => (Guid?)r.HouseholdId)
            .FirstOrDefaultAsync(cancellationToken);
        if (householdId is null || await access.FindAsync(householdId.Value, cancellationToken) is null)
        {
            return RecurringErrors.NotFound;
        }

        var any = await db.RecurringOccurrences.AnyAsync(
            o => o.RecurringTransactionId == query.RecurringId && o.Status == OccurrenceStatus.Confirmed,
            cancellationToken);
        return new ConfirmedHistoryResponse(any);
    }
}

// ---- occurrences in range -------------------------------------------------------

/// <summary>Resolved occurrences of the given templates in <c>[start, end)</c>. Templates the caller can't see are omitted.</summary>
public sealed record ListOccurrencesInRangeQuery(IReadOnlyList<Guid> Ids, DateOnly Start, DateOnly End)
    : IQuery<Result<IReadOnlyList<RecurringOccurrenceResponse>>>;

internal sealed class ListOccurrencesInRangeValidator : AbstractValidator<ListOccurrencesInRangeQuery>
{
    public ListOccurrencesInRangeValidator()
    {
        RuleFor(x => x.Start).NotEqual(default(DateOnly)).WithMessage("'start' is required.");
        RuleFor(x => x.End).GreaterThan(x => x.Start).WithMessage("'end' must be after 'start'.");
    }
}

internal sealed class ListOccurrencesInRangeHandler(IReadDb db, IHouseholdAccess access)
    : IQueryHandler<ListOccurrencesInRangeQuery, Result<IReadOnlyList<RecurringOccurrenceResponse>>>
{
    public async ValueTask<Result<IReadOnlyList<RecurringOccurrenceResponse>>> Handle(ListOccurrencesInRangeQuery query, CancellationToken cancellationToken)
    {
        if (query.Ids.Count > RecurringRequestErrors.MaxIds)
        {
            return RecurringRequestErrors.TooManyIds;
        }

        var ids = query.Ids.Distinct().ToList();
        var mine = access.MyHouseholdIds();
        List<RecurringOccurrenceResponse> occurrences = await db.RecurringOccurrences
            .Where(o => ids.Contains(o.RecurringTransactionId) && o.OccurrenceDate >= query.Start && o.OccurrenceDate < query.End)
            .Where(o => db.RecurringTransactions.Any(r => r.Id == o.RecurringTransactionId && mine.Contains(r.HouseholdId)))
            .OrderBy(o => o.OccurrenceDate)
            .ThenBy(o => o.Id)
            .Select(o => new RecurringOccurrenceResponse(o.Id, o.RecurringTransactionId, o.OccurrenceDate, o.Status, o.TransactionId, o.CreatedAt))
            .ToListAsync(cancellationToken);
        return occurrences;
    }
}

// ---- undo -------------------------------------------------------------------

/// <summary>
/// Deletes the posted transaction and flips the occurrence to skipped, in one transaction, so it never re-posts.
/// Needs the delete right on that transaction (auto-posted rows have no author: Admin or the toggle). Idempotent.
/// </summary>
public sealed record UndoOccurrenceCommand(Guid OccurrenceId) : ICommand<Result<RecurringOccurrenceResponse>>;

internal sealed class UndoOccurrenceHandler(
    IRecurringOccurrenceRepository occurrences,
    IRecurringTransactionRepository templates,
    ITransactionRepository transactions,
    IHouseholdAccess access,
    ICurrentUser user) : ICommandHandler<UndoOccurrenceCommand, Result<RecurringOccurrenceResponse>>
{
    public async ValueTask<Result<RecurringOccurrenceResponse>> Handle(UndoOccurrenceCommand command, CancellationToken cancellationToken)
    {
        var occurrence = await occurrences.GetAsync(command.OccurrenceId, cancellationToken);
        var (template, membership) = occurrence is null
            ? (null, null)
            : await TemplateAccess.FindAsync(templates, access, occurrence.RecurringTransactionId, cancellationToken);
        if (occurrence is null || template is null || membership is null)
        {
            return RecurringErrors.OccurrenceNotFound;
        }

        if (occurrence.TransactionId is { } transactionId && await transactions.GetAsync(transactionId, cancellationToken) is { } posted)
        {
            if (!HouseholdPolicy.CanDeleteEntry(membership.Role, membership.Permissions, user.Id, posted.CreatedBy))
            {
                return TransactionErrors.DeleteNotAllowed;
            }

            transactions.Remove(posted);
        }

        occurrence.MarkUndone();
        return RecurringOccurrenceResponse.From(occurrence);
    }
}

// ---- skip ahead -------------------------------------------------------------

/// <summary>Records an upcoming occurrence as skipped so it never posts. Idempotent; a posted one needs undo instead.</summary>
public sealed record SkipOccurrenceCommand(Guid RecurringId, DateOnly OccurrenceDate) : ICommand<Result<RecurringOccurrenceResponse>>;

internal sealed class SkipOccurrenceValidator : AbstractValidator<SkipOccurrenceCommand>
{
    public SkipOccurrenceValidator() =>
        RuleFor(x => x.OccurrenceDate).NotEqual(default(DateOnly)).WithMessage("Choose the date to skip.");
}

internal sealed class SkipOccurrenceHandler(
    IRecurringTransactionRepository templates,
    IRecurringOccurrenceRepository occurrences,
    IHouseholdAccess access,
    ICurrentUser user,
    TimeProvider clock) : ICommandHandler<SkipOccurrenceCommand, Result<RecurringOccurrenceResponse>>
{
    public async ValueTask<Result<RecurringOccurrenceResponse>> Handle(SkipOccurrenceCommand command, CancellationToken cancellationToken)
    {
        var (template, membership) = await TemplateAccess.FindAsync(templates, access, command.RecurringId, cancellationToken);
        if (template is null || membership is null)
        {
            return RecurringErrors.NotFound;
        }

        if (!HouseholdPolicy.CanChangeTemplate(membership.Role, membership.Permissions, user.Id, template.CreatedBy))
        {
            return RecurringErrors.EditNotAllowed;
        }

        if (!RecurrenceCalculator.IsOccurrence(template.Schedule, command.OccurrenceDate))
        {
            return RecurringErrors.NotADueDate;
        }

        var existing = await occurrences.FindAsync(template.Id, command.OccurrenceDate, cancellationToken);
        if (existing is not null)
        {
            return existing.Status == OccurrenceStatus.Skipped
                ? RecurringOccurrenceResponse.From(existing)
                : RecurringErrors.AlreadyConfirmed;
        }

        var skipped = RecurringOccurrence.SkipAhead(Guid.CreateVersion7(), template.Id, command.OccurrenceDate, clock.GetUtcNow());
        occurrences.Add(skipped);
        return RecurringOccurrenceResponse.From(skipped);
    }
}

// ---- recently posted ----------------------------------------------------------

/// <summary>Confirmed occurrences on or after <c>since</c>, newest first, with their template and transaction.</summary>
public sealed record ListRecentlyPostedQuery(Guid HouseholdId, DateOnly Since) : IQuery<Result<IReadOnlyList<RecentlyPostedItem>>>;

internal sealed class ListRecentlyPostedValidator : AbstractValidator<ListRecentlyPostedQuery>
{
    public ListRecentlyPostedValidator() =>
        RuleFor(x => x.Since).NotEqual(default(DateOnly)).WithMessage("'since' is required.");
}

internal sealed class ListRecentlyPostedHandler(IReadDb db) : IQueryHandler<ListRecentlyPostedQuery, Result<IReadOnlyList<RecentlyPostedItem>>>
{
    public async ValueTask<Result<IReadOnlyList<RecentlyPostedItem>>> Handle(ListRecentlyPostedQuery query, CancellationToken cancellationToken)
    {
        var templates = db.RecurringTransactions.Where(r => r.HouseholdId == query.HouseholdId);
        var occurrences = await db.RecurringOccurrences
            .Where(o => o.Status == OccurrenceStatus.Confirmed && o.OccurrenceDate >= query.Since && o.TransactionId != null)
            .Join(templates, o => o.RecurringTransactionId, r => r.Id, (o, r) => o)
            .OrderByDescending(o => o.OccurrenceDate)
            .ThenBy(o => o.Id)
            .Take(Paging.MaxUnpagedRows)
            .Select(o => new RecurringOccurrenceResponse(o.Id, o.RecurringTransactionId, o.OccurrenceDate, o.Status, o.TransactionId, o.CreatedAt))
            .ToListAsync(cancellationToken);

        var templateIds = occurrences.Select(o => o.RecurringTransactionId).Distinct().ToList();
        var transactionIds = occurrences.Select(o => o.TransactionId!.Value).ToList();
        var templateRows = await templates.Where(r => templateIds.Contains(r.Id)).ToRows().ToDictionaryAsync(r => r.Id, cancellationToken);
        var transactionRows = await db.Transactions
            .Where(t => t.HouseholdId == query.HouseholdId && transactionIds.Contains(t.Id))
            .ToResponses(db)
            .ToDictionaryAsync(t => t.Id, cancellationToken);

        return occurrences
            .Where(o => transactionRows.ContainsKey(o.TransactionId!.Value))
            .Select(o => new RecentlyPostedItem(
                o,
                RecurringTransactionResponse.From(templateRows[o.RecurringTransactionId]),
                transactionRows[o.TransactionId!.Value]))
            .ToList();
    }
}

// ---- reconcile (repair) --------------------------------------------------------

/// <summary>Not used by the app: posting is server-owned. Any member may run it; idempotent.</summary>
public sealed record ReconcileHouseholdCommand(Guid HouseholdId) : ICommand<Result<ReconcileResponse>>, INoTransaction;

internal sealed class ReconcileHouseholdHandler(IRecurringReconciler reconciler, IHouseholdAccess access)
    : ICommandHandler<ReconcileHouseholdCommand, Result<ReconcileResponse>>
{
    public async ValueTask<Result<ReconcileResponse>> Handle(ReconcileHouseholdCommand command, CancellationToken cancellationToken)
    {
        if (await access.FindAsync(command.HouseholdId, cancellationToken) is null)
        {
            return HouseholdErrors.NotAMember;
        }

        return await reconciler.ReconcileHouseholdAsync(command.HouseholdId, cancellationToken);
    }
}
