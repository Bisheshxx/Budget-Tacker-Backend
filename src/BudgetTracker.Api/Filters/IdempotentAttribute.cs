using System.Text;
using System.Text.Json;
using BudgetTracker.Api.Http;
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
/// The rule itself lives in <see cref="IdempotentExecution"/>, shared with the MCP tools.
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
        if (IdempotentExecution.ValidateKey(key, HeaderName) is { } invalid)
        {
            context.Result = invalid.ToActionResult(http);
            return;
        }

        var services = http.RequestServices;
        http.Request.EnableBuffering();
        string body;
        using (var reader = new StreamReader(http.Request.Body, Encoding.UTF8, leaveOpen: true))
        {
            body = await reader.ReadToEndAsync(http.RequestAborted);
        }

        http.Request.Body.Position = 0;
        var hash = IdempotentExecution.Hash(http.Request.Method, http.Request.Path, body);
        var json = services.GetRequiredService<IOptions<JsonOptions>>().Value.JsonSerializerOptions;

        var run = await services.GetRequiredService<IdempotentExecution>().RunAsync(
            key,
            hash,
            () => next(),
            executed => ToStored(executed, json),
            http.RequestAborted);

        switch (run.Claim)
        {
            case IdempotencyClaim.KeyReused:
                context.Result = IdempotencyErrors.KeyReuse.ToActionResult(http);
                return;
            case IdempotencyClaim.InProgress:
                context.Result = IdempotencyErrors.InProgress.ToActionResult(http);
                return;
            case IdempotencyClaim.Completed:
                var stored = run.Stored!;
                http.Response.Headers[ReplayedHeader] = "true";
                if (stored.Location is { } location)
                {
                    http.Response.Headers.Location = location;
                }

                context.Result = new ContentResult
                {
                    StatusCode = stored.StatusCode,
                    Content = stored.Body,
                    ContentType = stored.StatusCode >= 400 ? "application/problem+json" : "application/json",
                };
                return;
        }
    }

    /// <summary>The response a retry should get, or null when the request failed unexpectedly (the key is freed).</summary>
    private static StoredResponse? ToStored(ResourceExecutedContext executed, JsonSerializerOptions json)
    {
        (int Status, object? Value, string? Location) outcome = executed.Result switch
        {
            CreatedResult created => (created.StatusCode ?? 201, created.Value, created.Location),
            ObjectResult result => (result.StatusCode ?? 200, result.Value, null),
            Microsoft.AspNetCore.Mvc.Infrastructure.IStatusCodeActionResult result => (result.StatusCode ?? 200, null, null),
            _ => (0, null, null),
        };
        var (status, value, location) = outcome;

        if (executed.Exception is not null && !executed.ExceptionHandled || status is 0 or >= 500)
        {
            return null;
        }

        var serialized = value is null ? null : JsonSerializer.Serialize(value, value.GetType(), json);
        return new StoredResponse(status, serialized, location);
    }
}
