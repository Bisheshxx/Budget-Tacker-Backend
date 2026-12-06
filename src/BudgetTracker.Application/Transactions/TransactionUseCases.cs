using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Abstractions.Authorization;
using BudgetTracker.Application.Abstractions.Persistence;
using BudgetTracker.Domain.Categories;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.Recurring;
using BudgetTracker.Domain.SharedKernel;
using BudgetTracker.Domain.Transactions;
using FluentValidation;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace BudgetTracker.Application.Transactions;

/// <summary>
/// A transaction on the wire. <c>RecurringOwnerId</c> is the creator of the template that posted it (null for
/// ordinary entries or when the template is gone): the frontend names "whose" auto-posted entry it is.
/// </summary>
public sealed record TransactionResponse(
    Guid Id,
    Guid HouseholdId,
    Guid? CategoryId,
    TransactionType Type,
    int AmountCents,
    string? Note,
    DateOnly TransactionDate,
    DateTimeOffset CreatedAt,
    Guid? CreatedBy,
    Guid? UpdatedBy,
    DateTimeOffset? UpdatedAt,
    int Version,
    Guid? RecurringTransactionId,
    Guid? RecurringOwnerId)
{
    internal static TransactionResponse From(Transaction t, Guid? recurringOwnerId) => new(
        t.Id, t.HouseholdId, t.CategoryId, t.Type, t.AmountCents, t.Note, t.TransactionDate, t.CreatedAt,
        t.CreatedBy, t.UpdatedBy, t.UpdatedAt, t.Version, t.RecurringTransactionId, recurringOwnerId);
}

internal static class TransactionReads
{
    /// <summary>Projects to the wire shape, looking up the template's creator for auto-posted entries.</summary>
    public static IQueryable<TransactionResponse> ToResponses(this IQueryable<Transaction> rows, IReadDb db) =>
        rows.Select(t => new TransactionResponse(
            t.Id, t.HouseholdId, t.CategoryId, t.Type, t.AmountCents, t.Note, t.TransactionDate, t.CreatedAt,
            t.CreatedBy, t.UpdatedBy, t.UpdatedAt, t.Version, t.RecurringTransactionId,
            db.RecurringTransactions.Where(r => r.Id == t.RecurringTransactionId).Select(r => r.CreatedBy).FirstOrDefault()));
}

/// <summary>The editable fields, shared by create and update.</summary>
public interface ITransactionFields
{
    Guid? CategoryId { get; }

    TransactionType Type { get; }

    int AmountCents { get; }

    string? Note { get; }

    DateOnly TransactionDate { get; }
}

internal static class TransactionValidation
{
    public static void AddFieldRules<T>(this AbstractValidator<T> validator)
        where T : ITransactionFields
    {
        validator.RuleFor(x => x.Type).IsInEnum();
        validator.RuleFor(x => x.AmountCents).GreaterThan(0).WithMessage("The amount must be more than zero.");
        validator.RuleFor(x => x.Note).MaximumLength(Transaction.MaxNoteLength);
        validator.RuleFor(x => x.TransactionDate).NotEqual(default(DateOnly)).WithMessage("Choose a date.");
    }

    /// <summary>A category may be null (Uncategorized), a system one, or this household's own.</summary>
    public static async Task<bool> CategoryUsableAsync(ICategoryRepository categories, Guid? categoryId, Guid householdId, CancellationToken cancellationToken)
    {
        if (categoryId is null)
        {
            return true;
        }

        var category = await categories.GetAsync(categoryId.Value, cancellationToken);
        return category?.IsAvailableTo(householdId) == true;
    }
}

// ---- page -------------------------------------------------------------------

/// <summary>Newest first, keyset on <c>(transactionDate, id)</c>, optionally within <c>[from, to)</c>.</summary>
public sealed record ListTransactionsPageQuery(Guid HouseholdId, DateOnly? From, DateOnly? To, int Limit, string? Cursor)
    : IQuery<Result<Page<TransactionResponse>>>;

internal sealed class ListTransactionsPageValidator : AbstractValidator<ListTransactionsPageQuery>
{
    public ListTransactionsPageValidator()
    {
        RuleFor(x => x.Limit).InclusiveBetween(1, Paging.MaxLimit);
        RuleFor(x => x.To).GreaterThan(x => x.From).When(x => x.From is not null && x.To is not null).WithMessage("'to' must be after 'from'.");
    }
}

internal sealed class ListTransactionsPageHandler(IReadDb db) : IQueryHandler<ListTransactionsPageQuery, Result<Page<TransactionResponse>>>
{
    private sealed record Position(DateOnly Date, Guid Id);

    public async ValueTask<Result<Page<TransactionResponse>>> Handle(ListTransactionsPageQuery query, CancellationToken cancellationToken)
    {
        if (!Paging.TryDecode<Position>(query.Cursor, out var after))
        {
            return Paging.InvalidCursor;
        }

        var rows = db.Transactions.Where(t => t.HouseholdId == query.HouseholdId);
        if (query.From is { } from)
        {
            rows = rows.Where(t => t.TransactionDate >= from);
        }

        if (query.To is { } to)
        {
            rows = rows.Where(t => t.TransactionDate < to);
        }

        if (after is not null)
        {
            rows = rows.Where(t => t.TransactionDate < after.Date || (t.TransactionDate == after.Date && t.Id.CompareTo(after.Id) < 0));
        }

        var items = await rows
            .OrderByDescending(t => t.TransactionDate)
            .ThenByDescending(t => t.Id)
            .Take(query.Limit + 1)
            .ToResponses(db)
            .ToListAsync(cancellationToken);

        var last = query.Limit - 1;
        var next = items.Count > query.Limit ? Paging.Encode(new Position(items[last].TransactionDate, items[last].Id)) : null;
        return new Page<TransactionResponse>(items.Take(query.Limit).ToList(), next);
    }
}

// ---- range ------------------------------------------------------------------

/// <summary>Every transaction in <c>[start, end)</c>, oldest first, up to the unpaged cap.</summary>
public sealed record ListTransactionsInRangeQuery(Guid HouseholdId, DateOnly Start, DateOnly End)
    : IQuery<Result<IReadOnlyList<TransactionResponse>>>;

internal sealed class ListTransactionsInRangeValidator : AbstractValidator<ListTransactionsInRangeQuery>
{
    public ListTransactionsInRangeValidator()
    {
        RuleFor(x => x.Start).NotEqual(default(DateOnly)).WithMessage("'start' is required.");
        RuleFor(x => x.End).GreaterThan(x => x.Start).WithMessage("'end' must be after 'start'.");
    }
}

internal sealed class ListTransactionsInRangeHandler(IReadDb db)
    : IQueryHandler<ListTransactionsInRangeQuery, Result<IReadOnlyList<TransactionResponse>>>
{
    public async ValueTask<Result<IReadOnlyList<TransactionResponse>>> Handle(ListTransactionsInRangeQuery query, CancellationToken cancellationToken)
    {
        var items = await db.Transactions
            .Where(t => t.HouseholdId == query.HouseholdId && t.TransactionDate >= query.Start && t.TransactionDate < query.End)
            .OrderBy(t => t.TransactionDate)
            .ThenBy(t => t.Id)
            .Take(Paging.MaxUnpagedRows + 1)
            .ToResponses(db)
            .ToListAsync(cancellationToken);

        return items.Count > Paging.MaxUnpagedRows ? Paging.RangeTooLarge : items;
    }
}

// ---- create -----------------------------------------------------------------

/// <summary>A member records an entry by hand. Clients can never link one to a template.</summary>
public sealed record CreateTransactionCommand(
    Guid HouseholdId,
    Guid? CategoryId,
    TransactionType Type,
    int AmountCents,
    string? Note,
    DateOnly TransactionDate) : ICommand<Result<TransactionResponse>>, ITransactionFields;

internal sealed class CreateTransactionValidator : AbstractValidator<CreateTransactionCommand>
{
    public CreateTransactionValidator() => this.AddFieldRules();
}

internal sealed class CreateTransactionHandler(
    ITransactionRepository transactions,
    ICategoryRepository categories,
    IHouseholdAccess access,
    ICurrentUser user,
    TimeProvider clock) : ICommandHandler<CreateTransactionCommand, Result<TransactionResponse>>
{
    public async ValueTask<Result<TransactionResponse>> Handle(CreateTransactionCommand command, CancellationToken cancellationToken)
    {
        if (await access.FindAsync(command.HouseholdId, cancellationToken) is null)
        {
            return HouseholdErrors.NotAMember;
        }

        if (!await TransactionValidation.CategoryUsableAsync(categories, command.CategoryId, command.HouseholdId, cancellationToken))
        {
            return TransactionErrors.CategoryUnavailable;
        }

        var recorded = Transaction.Record(
            Guid.CreateVersion7(),
            command.HouseholdId,
            user.Id,
            command.CategoryId,
            command.Type,
            command.AmountCents,
            command.Note,
            command.TransactionDate,
            clock.GetUtcNow());
        if (recorded.IsFailure)
        {
            return recorded.Error;
        }

        transactions.Add(recorded.Value);
        return TransactionResponse.From(recorded.Value, recurringOwnerId: null);
    }
}

// ---- update -----------------------------------------------------------------

/// <summary>Author, Admin, or the edit toggle. <c>Version</c> must match (optimistic concurrency).</summary>
public sealed record UpdateTransactionCommand(
    Guid TransactionId,
    Guid? CategoryId,
    TransactionType Type,
    int AmountCents,
    string? Note,
    DateOnly TransactionDate,
    int Version) : ICommand<Result<TransactionResponse>>, ITransactionFields;

internal sealed class UpdateTransactionValidator : AbstractValidator<UpdateTransactionCommand>
{
    public UpdateTransactionValidator()
    {
        this.AddFieldRules();
        RuleFor(x => x.Version).GreaterThan(0);
    }
}

internal sealed class UpdateTransactionHandler(
    ITransactionRepository transactions,
    ICategoryRepository categories,
    IRecurringTransactionRepository templates,
    IHouseholdAccess access,
    ICurrentUser user,
    TimeProvider clock) : ICommandHandler<UpdateTransactionCommand, Result<TransactionResponse>>
{
    public async ValueTask<Result<TransactionResponse>> Handle(UpdateTransactionCommand command, CancellationToken cancellationToken)
    {
        var transaction = await transactions.GetAsync(command.TransactionId, cancellationToken);
        var membership = transaction is null ? null : await access.FindAsync(transaction.HouseholdId, cancellationToken);
        if (transaction is null || membership is null)
        {
            return TransactionErrors.NotFound;
        }

        if (!HouseholdPolicy.CanEditEntry(membership.Role, membership.Permissions, user.Id, transaction.CreatedBy))
        {
            return TransactionErrors.EditNotAllowed;
        }

        if (!await TransactionValidation.CategoryUsableAsync(categories, command.CategoryId, transaction.HouseholdId, cancellationToken))
        {
            return TransactionErrors.CategoryUnavailable;
        }

        var template = transaction.RecurringTransactionId is { } templateId ? await templates.GetAsync(templateId, cancellationToken) : null;
        var updated = transaction.Update(
            user.Id,
            command.Version,
            command.CategoryId,
            command.Type,
            command.AmountCents,
            command.Note,
            command.TransactionDate,
            template?.Name,
            clock.GetUtcNow());

        return updated.IsFailure ? updated.Error : TransactionResponse.From(transaction, template?.CreatedBy);
    }
}

// ---- delete -----------------------------------------------------------------

/// <summary>
/// Author, Admin, or the delete toggle. An entry posted by a template is undone, not just deleted: its occurrence
/// flips to skipped in the same transaction, so the next reconcile never re-posts it.
/// </summary>
public sealed record DeleteTransactionCommand(Guid TransactionId) : ICommand<Result>;

internal sealed class DeleteTransactionHandler(
    ITransactionRepository transactions,
    IRecurringOccurrenceRepository occurrences,
    IHouseholdAccess access,
    ICurrentUser user) : ICommandHandler<DeleteTransactionCommand, Result>
{
    public async ValueTask<Result> Handle(DeleteTransactionCommand command, CancellationToken cancellationToken)
    {
        var transaction = await transactions.GetAsync(command.TransactionId, cancellationToken);
        var membership = transaction is null ? null : await access.FindAsync(transaction.HouseholdId, cancellationToken);
        if (transaction is null || membership is null)
        {
            return Result.Failure(TransactionErrors.NotFound);
        }

        if (!HouseholdPolicy.CanDeleteEntry(membership.Role, membership.Permissions, user.Id, transaction.CreatedBy))
        {
            return Result.Failure(TransactionErrors.DeleteNotAllowed);
        }

        if (transaction.RecurringTransactionId is not null
            && await occurrences.FindByTransactionAsync(transaction.Id, cancellationToken) is { } occurrence)
        {
            occurrence.MarkUndone();
        }

        transactions.Remove(transaction);
        return Result.Success();
    }
}
