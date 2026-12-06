using BudgetTracker.Api.Filters;
using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Transactions;
using BudgetTracker.Application.Transactions.CreateTransaction;
using BudgetTracker.Application.Transactions.DeleteTransaction;
using BudgetTracker.Application.Transactions.ListTransactionsInRange;
using BudgetTracker.Application.Transactions.ListTransactionsPage;
using BudgetTracker.Application.Transactions.UpdateTransaction;
using BudgetTracker.Domain.Transactions;
using Mediator;
using Microsoft.AspNetCore.Mvc;

namespace BudgetTracker.Api.Controllers;

/// <summary><c>ITransactionRepository</c>. Lists and creates are under the household; changes are addressed by transaction id.</summary>
[Route(ApiRoutes.V1)]
public sealed class TransactionsController(ISender sender) : ApiControllerBase(sender)
{
    public sealed record NewTransactionRequest(Guid? CategoryId, TransactionType Type, int AmountCents, string? Note, DateOnly TransactionDate);

    public sealed record TransactionUpdateRequest(Guid? CategoryId, TransactionType Type, int AmountCents, string? Note, DateOnly TransactionDate, int Version);

    [HttpGet("households/{householdId:guid}/transactions")]
    [ProducesResponseType<Page<TransactionResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Page(
        Guid householdId,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] int? limit,
        [FromQuery] string? cursor,
        CancellationToken ct) =>
        FromResult(await Sender.Send(new ListTransactionsPageQuery(householdId, from, to, limit ?? Paging.DefaultLimit, cursor), ct));

    [HttpGet("households/{householdId:guid}/transactions/range")]
    [ProducesResponseType<IReadOnlyList<TransactionResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Range(Guid householdId, [FromQuery] DateOnly? start, [FromQuery] DateOnly? end, CancellationToken ct) =>
        FromResult(await Sender.Send(new ListTransactionsInRangeQuery(householdId, start ?? default, end ?? default), ct));

    [HttpPost("households/{householdId:guid}/transactions")]
    [Idempotent]
    [ProducesResponseType<TransactionResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(Guid householdId, NewTransactionRequest request, CancellationToken ct) =>
        CreatedAt(
            await Sender.Send(
                new CreateTransactionCommand(householdId, request.CategoryId, request.Type, request.AmountCents, request.Note, request.TransactionDate),
                ct),
            t => $"transactions/{t.Id}");

    [HttpPut("transactions/{transactionId:guid}")]
    [ProducesResponseType<TransactionResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid transactionId, TransactionUpdateRequest request, CancellationToken ct) =>
        FromResult(await Sender.Send(
            new UpdateTransactionCommand(
                transactionId, request.CategoryId, request.Type, request.AmountCents, request.Note, request.TransactionDate, request.Version),
            ct));

    [HttpDelete("transactions/{transactionId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid transactionId, CancellationToken ct) =>
        FromResult(await Sender.Send(new DeleteTransactionCommand(transactionId), ct));
}
