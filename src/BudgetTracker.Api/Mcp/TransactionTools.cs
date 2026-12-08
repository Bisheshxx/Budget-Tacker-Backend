using System.ComponentModel;
using System.Text.Json;
using BudgetTracker.Api.Http;
using BudgetTracker.Application.Transactions;
using BudgetTracker.Application.Transactions.CreateTransaction;
using BudgetTracker.Domain.SharedKernel;
using BudgetTracker.Domain.Transactions;
using BudgetTracker.Infrastructure.Idempotency;
using Mediator;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace BudgetTracker.Api.Mcp;

[McpServerToolType]
public sealed class TransactionTools(ISender sender, McpAccess access, IdempotentExecution idempotency)
{
    public const string CreateTransactionName = "create_transaction";

    private const string ReplayedNote =
        "Replayed: an earlier call with this idempotencyKey already did this; nothing new was created.";

    [McpServerTool(Name = CreateTransactionName, Title = "Record a transaction", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description(
        "Records an income or expense in a household, authored by the signed-in user. " +
        "Which household: if the user names a group (or says \"group\" / \"shared\" and names it), use that group; otherwise use their Personal household (isPersonal = true), without asking. " +
        "If a named group matches more than one household, or none, ask the user instead of guessing. " +
        "Amounts are whole cents (12.50 is 1250). Returns the created transaction. " +
        "To make a retry safe, pass an idempotencyKey: retrying with the same key returns the first result instead of creating a duplicate.")]
    public async Task<CallToolResult> CreateTransaction(
        [Description("The household id, from list_households: the named group, or the Personal household when no group is named.")] Guid householdId,
        [Description("\"expense\" or \"income\".")] TransactionType type,
        [Description("The amount in whole cents, greater than zero (12.50 is 1250).")] int amountCents,
        [Description("The date it happened, YYYY-MM-DD, in the household's time zone (usually today there).")] DateOnly transactionDate,
        [Description("Optional category id, from list_categories.")] Guid? categoryId = null,
        [Description("Optional short note, such as the shop or what it was for.")] string? note = null,
        [Description(
            "Optional but recommended: a new random string (8 to 64 characters, a UUID is ideal) made once for this transaction. " +
            "Reuse it only when retrying this same transaction (for example after a timeout); use a fresh one for every other transaction, even an identical-looking one.")]
        string? idempotencyKey = null,
        CancellationToken cancellationToken = default)
    {
        // Like the REST header: no key (or an empty one) means no deduplication.
        var hasKey = !string.IsNullOrEmpty(idempotencyKey);
        if (hasKey && IdempotentExecution.ValidateKey(idempotencyKey!, nameof(idempotencyKey)) is { } invalidKey)
        {
            return McpResults.Failure(invalidKey);
        }

        if (await access.RequireMemberAsync(householdId, cancellationToken) is { } denied)
        {
            return denied;
        }

        var command = new CreateTransactionCommand(householdId, categoryId, type, amountCents, note, transactionDate);
        if (!hasKey)
        {
            return McpResults.From(await sender.Send(command, cancellationToken));
        }

        var hash = IdempotentExecution.Hash("mcp", CreateTransactionName, JsonSerializer.Serialize(command, McpResults.Json));

        var run = await idempotency.RunAsync(
            idempotencyKey!,
            hash,
            async () => await sender.Send(command, cancellationToken),
            ToStored,
            cancellationToken);

        return run.Claim switch
        {
            IdempotencyClaim.KeyReused => McpResults.Failure(IdempotencyErrors.KeyReuse),
            IdempotencyClaim.InProgress => McpResults.Failure(IdempotencyErrors.InProgress),
            IdempotencyClaim.Completed => McpResults.FromJson(run.Stored!.Body!, isError: run.Stored.StatusCode >= 400, ReplayedNote),
            _ => McpResults.From(run.Result!),
        };
    }

    /// <summary>Successes and expected failures are kept for a retry; an unexpected failure frees the key.</summary>
    private static StoredResponse? ToStored(Result<TransactionResponse> result)
    {
        if (result.IsFailure)
        {
            var status = ErrorResults.StatusFor(result.Error.Type);
            return status >= 500 ? null : new StoredResponse(status, McpResults.ErrorJson(result.Error), null);
        }

        return new StoredResponse(StatusCodes.Status201Created, JsonSerializer.Serialize(result.Value, McpResults.Json), null);
    }
}
