using System.Text.Json;
using BudgetTracker.Api.Http;
using BudgetTracker.Domain.SharedKernel;
using ModelContextProtocol.Protocol;

namespace BudgetTracker.Api.Mcp;

/// <summary>
/// Maps a use-case <see cref="Result"/> to an MCP tool result. Success: the value as structured content (and the same
/// JSON as text, for clients that only read text). Failure: <c>isError</c> with <c>{ code, message, errors }</c>,
/// using the same stable dotted codes as the REST API's problem+json.
/// </summary>
public static class McpResults
{
    /// <summary>The API's JSON policy (camelCase, kebab-case enums), used for tool output and for tool input schemas.</summary>
    public static JsonSerializerOptions Json { get; } = CreateJson();

    public static CallToolResult From<T>(Result<T> result) =>
        result.IsFailure ? Failure(result.Error) : Success(result.Value);

    public static CallToolResult Success<T>(T value) => FromJson(JsonSerializer.Serialize(value, Json), isError: false);

    public static CallToolResult Failure(Error error) => FromJson(ErrorJson(error), isError: true);

    /// <summary>The body stored for a failed create, replayed as-is to a retry.</summary>
    public static string ErrorJson(Error error) =>
        JsonSerializer.Serialize(new ToolError(error.Code, error.Detail, error.Errors), Json);

    public static CallToolResult FromJson(string json, bool isError, string? note = null)
    {
        using var document = JsonDocument.Parse(json);
        List<ContentBlock> content = [new TextContentBlock { Text = json }];
        if (note is not null)
        {
            content.Add(new TextContentBlock { Text = note });
        }

        return new CallToolResult
        {
            Content = content,
            StructuredContent = document.RootElement.Clone(),
            IsError = isError ? true : null,
        };
    }

    private static JsonSerializerOptions CreateJson()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        JsonDefaults.Apply(options);
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }

    private sealed record ToolError(string Code, string Message, IReadOnlyDictionary<string, string[]>? Errors);
}
