using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BudgetTracker.Api.Http;
using BudgetTracker.Application.Abstractions;
using BudgetTracker.Domain.SharedKernel;
using BudgetTracker.Infrastructure.Idempotency;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Options;

namespace BudgetTracker.Api.Filters;

/// <summary>
/// For POST create endpoints: an optional <c>Idempotency-Key</c> (8..64 chars) makes retries safe. The first
/// response (2xx or 4xx) is stored per (user, key) for 24 hours with a hash of method, path and body. A replay gets
/// the same status and body plus <c>Idempotent-Replayed: true</c>; the same key with a different request is 422
/// <c>idempotency.key-reuse</c>; while the first is still running, 409 <c>idempotency.in-progress</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class IdempotentAttribute : Attribute, IAsyncResourceFilter
{
    public const string HeaderName = "Idempotency-Key";
    public const string ReplayedHeader = "Idempotent-Replayed";

    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        var http = context.HttpContext;
        if (!http.Request.Headers.TryGetValue(HeaderName, out var values) || string.IsNullOrEmpty(values.ToString()))
        {
            await next();
            return;
        }

        var key = values.ToString();
        if (key.Length is < 8 or > 64)
        {
            const string message = "Idempotency-Key must be 8 to 64 characters.";
            context.Result = Error.Validation("validation.failed", message, new Dictionary<string, string[]> { [HeaderName] = [message] })
                .ToActionResult(http);
            return;
        }

        var services = http.RequestServices;
        var store = services.GetRequiredService<IdempotencyStore>();
        var userId = services.GetRequiredService<ICurrentUser>().Id;

        http.Request.EnableBuffering();
        string body;
        using (var reader = new StreamReader(http.Request.Body, Encoding.UTF8, leaveOpen: true))
        {
            body = await reader.ReadToEndAsync(http.RequestAborted);
        }

        http.Request.Body.Position = 0;
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{http.Request.Method}\n{http.Request.Path}\n{body}")));

        var (claim, stored) = await store.ClaimAsync(userId, key, hash, http.RequestAborted);
        switch (claim)
        {
            case IdempotencyClaim.KeyReused:
                context.Result = IdempotencyErrors.KeyReuse.ToActionResult(http);
                return;
            case IdempotencyClaim.InProgress:
                context.Result = IdempotencyErrors.InProgress.ToActionResult(http);
                return;
            case IdempotencyClaim.Completed:
                http.Response.Headers[ReplayedHeader] = "true";
                if (stored!.ResponseLocation is { } location)
                {
                    http.Response.Headers.Location = location;
                }

                context.Result = new ContentResult
                {
                    StatusCode = stored.StatusCode,
                    Content = stored.ResponseBody,
                    ContentType = stored.StatusCode >= 400 ? "application/problem+json" : "application/json",
                };
                return;
        }

        ResourceExecutedContext executed;
        try
        {
            executed = await next();
        }
        catch
        {
            await store.ReleaseAsync(userId, key, CancellationToken.None);
            throw;
        }

        (int Status, object? Value, string? Location) outcome = executed.Result switch
        {
            CreatedResult created => (created.StatusCode ?? 201, created.Value, created.Location),
            ObjectResult result => (result.StatusCode ?? 200, result.Value, null),
            Microsoft.AspNetCore.Mvc.Infrastructure.IStatusCodeActionResult result => (result.StatusCode ?? 200, null, null),
            _ => (0, null, null),
        };
        var (status, value, locationHeader) = outcome;

        if (executed.Exception is not null && !executed.ExceptionHandled || status is 0 or >= 500)
        {
            await store.ReleaseAsync(userId, key, CancellationToken.None);
            return;
        }

        var json = services.GetRequiredService<IOptions<JsonOptions>>().Value.JsonSerializerOptions;
        var serialized = value is null ? null : JsonSerializer.Serialize(value, value.GetType(), json);
        await store.CompleteAsync(userId, key, status, serialized, locationHeader, CancellationToken.None);
    }
}

public static class IdempotencyErrors
{
    public static Error KeyReuse { get; } =
        Error.Validation("idempotency.key-reuse", "That Idempotency-Key was already used for a different request.");

    public static Error InProgress { get; } =
        Error.Conflict("idempotency.in-progress", "This request is still being processed. Try again in a moment.");
}
