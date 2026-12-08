using System.Security.Cryptography;
using System.Text;
using BudgetTracker.Application.Abstractions;
using BudgetTracker.Domain.SharedKernel;
using BudgetTracker.Infrastructure.Idempotency;

namespace BudgetTracker.Api.Http;

/// <summary>What a create stored under its key: replayed as-is to a retry.</summary>
public sealed record StoredResponse(int StatusCode, string? Body, string? Location);

/// <summary>
/// The outcome of <see cref="IdempotentExecution.RunAsync{T}"/>: <see cref="IdempotencyClaim.Started"/> carries the
/// action's <see cref="Result"/>, <see cref="IdempotencyClaim.Completed"/> the <see cref="Stored"/> first response;
/// <see cref="IdempotencyClaim.KeyReused"/> and <see cref="IdempotencyClaim.InProgress"/> carry neither.
/// </summary>
public sealed record IdempotentRun<T>(IdempotencyClaim Claim, T? Result, StoredResponse? Stored);

/// <summary>
/// The one idempotency rule, shared by the REST <c>[Idempotent]</c> filter and the MCP create tools: the first
/// response (2xx or 4xx) is stored per (actor, key) for 24 hours with a hash of the request; a retry with the same
/// key and request gets that response back, the same key with a different request is <c>idempotency.key-reuse</c>,
/// and while the first is still running <c>idempotency.in-progress</c>. A 5xx or an exception frees the key.
/// </summary>
public sealed class IdempotentExecution(IdempotencyStore store, ICurrentUser user)
{
    public const int MinKeyLength = 8;
    public const int MaxKeyLength = 64;

    /// <summary>The validation failure for a key of the wrong length, reported under <paramref name="field"/>; null when valid.</summary>
    public static Error? ValidateKey(string key, string field)
    {
        if (key.Length is >= MinKeyLength and <= MaxKeyLength)
        {
            return null;
        }

        var message = $"{field} must be {MinKeyLength} to {MaxKeyLength} characters.";
        return Error.Validation("validation.failed", message, new Dictionary<string, string[]> { [field] = [message] });
    }

    /// <summary>SHA-256 (lower-case hex) of the parts joined by newlines: what identifies "the same request".</summary>
    public static string Hash(params string[] parts) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', parts))));

    /// <summary>
    /// Claims <paramref name="key"/> and runs <paramref name="action"/> only on a first sight. <paramref name="toStored"/>
    /// turns its result into what a retry should get, or null to free the key (an unexpected failure).
    /// </summary>
    public async Task<IdempotentRun<T>> RunAsync<T>(
        string key,
        string requestHash,
        Func<Task<T>> action,
        Func<T, StoredResponse?> toStored,
        CancellationToken cancellationToken)
    {
        var userId = user.Id;
        var (claim, stored) = await store.ClaimAsync(userId, key, requestHash, cancellationToken);
        switch (claim)
        {
            case IdempotencyClaim.Completed:
                return new(claim, default, new StoredResponse(stored!.StatusCode!.Value, stored.ResponseBody, stored.ResponseLocation));
            case IdempotencyClaim.KeyReused or IdempotencyClaim.InProgress:
                return new(claim, default, null);
        }

        T result;
        try
        {
            result = await action();
        }
        catch
        {
            await store.ReleaseAsync(userId, key, CancellationToken.None);
            throw;
        }

        if (toStored(result) is { } response)
        {
            await store.CompleteAsync(userId, key, response.StatusCode, response.Body, response.Location, CancellationToken.None);
        }
        else
        {
            await store.ReleaseAsync(userId, key, CancellationToken.None);
        }

        return new(claim, result, null);
    }
}

public static class IdempotencyErrors
{
    public static Error KeyReuse { get; } =
        Error.Validation("idempotency.key-reuse", "That Idempotency-Key was already used for a different request.");

    public static Error InProgress { get; } =
        Error.Conflict("idempotency.in-progress", "This request is still being processed. Try again in a moment.");
}
