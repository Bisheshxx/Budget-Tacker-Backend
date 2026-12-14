using BudgetTracker.Api.Filters;
using BudgetTracker.Application.Recurring;
using BudgetTracker.Application.Recurring.CreateRecurring;
using BudgetTracker.Application.Recurring.DeactivateRecurring;
using BudgetTracker.Application.Recurring.DeleteRecurring;
using BudgetTracker.Application.Recurring.GetConfirmedHistory;
using BudgetTracker.Application.Recurring.ListOccurrencesInRange;
using BudgetTracker.Application.Recurring.ListRecentlyPosted;
using BudgetTracker.Application.Recurring.ListRecurring;
using BudgetTracker.Application.Recurring.ReconcileHousehold;
using BudgetTracker.Application.Recurring.SkipOccurrence;
using BudgetTracker.Application.Recurring.UndoOccurrence;
using BudgetTracker.Application.Recurring.UpdateRecurring;
using BudgetTracker.Domain.Recurring;
using Mediator;
using Microsoft.AspNetCore.Mvc;

namespace BudgetTracker.Api.Controllers;

/// <summary>
/// <c>IRecurringTransactionRepository</c>. Posting is server-owned (the hourly worker, plus an inline reconcile when a
/// template is created or edited); <c>.../recurring/reconcile</c> exists only for repair and tests.
/// </summary>
[Route(ApiRoutes.V1)]
public sealed class RecurringController(ISender sender) : ApiControllerBase(sender)
{
    public sealed record RecurringRequest(
        Guid CategoryId,
        string Name,
        int AmountCents,
        RecurringKind Kind,
        RecurringFrequency Frequency,
        MonthlyRuleDto? MonthlyRule,
        DateOnly FirstDueDate);

    public sealed record SkipRequest(DateOnly OccurrenceDate);

    [HttpGet("households/{householdId:guid}/recurring")]
    [ProducesResponseType<IReadOnlyList<RecurringTransactionResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(Guid householdId, [FromQuery] bool? active, CancellationToken ct) =>
        FromResult(await Sender.Send(new ListRecurringQuery(householdId, active), ct));

    [HttpPost("households/{householdId:guid}/recurring")]
    [Idempotent]
    [ProducesResponseType<RecurringTransactionResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(Guid householdId, RecurringRequest r, CancellationToken ct) =>
        CreatedAt(
            await Sender.Send(
                new CreateRecurringCommand(householdId, r.CategoryId, r.Name, r.AmountCents, r.Kind, r.Frequency, r.MonthlyRule, r.FirstDueDate),
                ct),
            t => $"recurring/{t.Id}");

    [HttpGet("households/{householdId:guid}/recurring/recently-posted")]
    [ProducesResponseType<IReadOnlyList<RecentlyPostedItem>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RecentlyPosted(Guid householdId, [FromQuery] DateOnly? since, CancellationToken ct) =>
        FromResult(await Sender.Send(new ListRecentlyPostedQuery(householdId, since ?? default), ct));

    [HttpPost("households/{householdId:guid}/recurring/reconcile")]
    [ProducesResponseType<ReconcileResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Reconcile(Guid householdId, CancellationToken ct) =>
        FromResult(await Sender.Send(new ReconcileHouseholdCommand(householdId), ct));

    [HttpPut("recurring/{recurringId:guid}")]
    [ProducesResponseType<RecurringTransactionResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid recurringId, RecurringRequest r, CancellationToken ct) =>
        FromResult(await Sender.Send(
            new UpdateRecurringCommand(recurringId, r.CategoryId, r.Name, r.AmountCents, r.Kind, r.Frequency, r.MonthlyRule, r.FirstDueDate),
            ct));

    [HttpPost("recurring/{recurringId:guid}/deactivate")]
    [ProducesResponseType<RecurringTransactionResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Deactivate(Guid recurringId, CancellationToken ct) =>
        FromResult(await Sender.Send(new DeactivateRecurringCommand(recurringId), ct));

    [HttpDelete("recurring/{recurringId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid recurringId, CancellationToken ct) =>
        FromResult(await Sender.Send(new DeleteRecurringCommand(recurringId), ct));

    [HttpGet("recurring/{recurringId:guid}/confirmed-history")]
    [ProducesResponseType<ConfirmedHistoryResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ConfirmedHistory(Guid recurringId, CancellationToken ct) =>
        FromResult(await Sender.Send(new GetConfirmedHistoryQuery(recurringId), ct));

    [HttpPost("recurring/{recurringId:guid}/occurrences/skip")]
    [ProducesResponseType<RecurringOccurrenceResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Skip(Guid recurringId, SkipRequest request, CancellationToken ct) =>
        FromResult(await Sender.Send(new SkipOccurrenceCommand(recurringId, request.OccurrenceDate), ct));

    [HttpGet("recurring/occurrences")]
    [ProducesResponseType<IReadOnlyList<RecurringOccurrenceResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Occurrences([FromQuery] Guid[]? ids, [FromQuery] DateOnly? start, [FromQuery] DateOnly? end, CancellationToken ct) =>
        FromResult(await Sender.Send(new ListOccurrencesInRangeQuery(ids ?? [], start ?? default, end ?? default), ct));

    [HttpPost("recurring/occurrences/{occurrenceId:guid}/undo")]
    [ProducesResponseType<RecurringOccurrenceResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Undo(Guid occurrenceId, CancellationToken ct) =>
        FromResult(await Sender.Send(new UndoOccurrenceCommand(occurrenceId), ct));
}
