using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Abstractions.Events;
using BudgetTracker.Application.Abstractions.Persistence;
using BudgetTracker.Domain.Recurring;
using BudgetTracker.Domain.SharedKernel;
using BudgetTracker.Domain.Transactions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace BudgetTracker.Application.Recurring;

/// <summary>
/// Posts everything Due for one household, as the system (no actor, <c>createdBy</c> null). "Today" comes from the
/// household's IANA zone. Catch-up is unbounded: every missed occurrence since a template's first due date posts.
/// Idempotent and safe to run concurrently; the unique indexes decide the winner.
/// </summary>
public interface IRecurringReconciler
{
    Task<ReconcileResponse> ReconcileHouseholdAsync(Guid householdId, CancellationToken cancellationToken);
}

internal sealed partial class ReconcileService(
    IReadDb db,
    IOccurrencePoster poster,
    IHouseholdChangeFeed changes,
    TimeProvider clock,
    ILogger<ReconcileService> logger) : IRecurringReconciler
{
    public async Task<ReconcileResponse> ReconcileHouseholdAsync(Guid householdId, CancellationToken cancellationToken)
    {
        var household = await db.Households
            .Where(h => h.Id == householdId)
            .Select(h => new { h.Settings.TimeZone })
            .FirstOrDefaultAsync(cancellationToken);
        if (household is null)
        {
            return new ReconcileResponse(0, 0);
        }

        var today = HouseholdCalendar.Today(clock.GetUtcNow(), household.TimeZone);
        var templates = await db.RecurringTransactions
            .Where(r => r.HouseholdId == householdId && r.Active)
            .ToRows()
            .ToListAsync(cancellationToken);
        if (templates.Count == 0)
        {
            return new ReconcileResponse(0, 0);
        }

        var ids = templates.Select(t => t.Id).ToList();
        var resolved = await db.RecurringOccurrences
            .Where(o => ids.Contains(o.RecurringTransactionId))
            .Select(o => new { o.RecurringTransactionId, o.OccurrenceDate })
            .ToListAsync(cancellationToken);

        var byId = templates.ToDictionary(t => t.Id);
        var due = DueCalculator.Compute(
            templates.Select(t => new DueTemplate(t.Id, t.Name, t.Active, t.Schedule)),
            DateOnly.MinValue,
            today,
            resolved.Select(o => (o.RecurringTransactionId, o.OccurrenceDate)));

        int posted = 0, duplicates = 0;
        foreach (var item in due)
        {
            var template = byId[item.Template.Id];
            var outcome = await poster.PostAsync(
                new OccurrencePost(
                    template.Id,
                    householdId,
                    template.CategoryId,
                    template.Kind == RecurringKind.Income ? TransactionType.Income : TransactionType.Expense,
                    template.AmountCents,
                    Transaction.NoteFor(null, template.Name),
                    item.OccurrenceDate),
                cancellationToken);

            switch (outcome)
            {
                case PostOutcome.Posted:
                    posted++;
                    break;
                case PostOutcome.AlreadyPosted:
                    duplicates++;
                    break;
            }
        }

        if (posted > 0)
        {
            LogPosted(householdId, posted, duplicates, today);
            changes.Publish(new HouseholdChanged(householdId, [ChangedResources.Transactions, ChangedResources.Recurring]));
        }

        return new ReconcileResponse(posted, duplicates);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Reconciled household {HouseholdId}: posted {Posted}, already posted {Duplicates}, today {Today}.")]
    private partial void LogPosted(Guid householdId, int posted, int duplicates, DateOnly today);
}

/// <summary>Creating or editing a template reconciles its household right after the commit, so anything Due posts now.</summary>
internal sealed partial class ReconcileOnScheduleChanged(IRecurringReconciler reconciler, ILogger<ReconcileOnScheduleChanged> logger)
    : IDomainEventConsumer<RecurringScheduleChanged>
{
    public async Task HandleAsync(RecurringScheduleChanged domainEvent, CancellationToken cancellationToken)
    {
        try
        {
            await reconciler.ReconcileHouseholdAsync(domainEvent.HouseholdId, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The template is saved; the hourly worker will post anything this missed.
            LogFailed(ex, domainEvent.HouseholdId);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Inline reconcile failed for household {HouseholdId}; the worker will retry.")]
    private partial void LogFailed(Exception ex, Guid householdId);
}
