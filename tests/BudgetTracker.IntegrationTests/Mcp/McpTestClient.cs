using System.Text.Json;
using BudgetTracker.IntegrationTests.Infrastructure;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit;
using static BudgetTracker.IntegrationTests.Infrastructure.TestUsers;

namespace BudgetTracker.IntegrationTests.Mcp;

/// <summary>Connects the SDK's MCP client to <c>/mcp</c> through a signed-in user's HTTP client (their bearer token).</summary>
public static class McpTestClient
{
    public static Task<McpClient> ConnectAsync(TestUser user) => ConnectAsync(user.Client);

    public static async Task<McpClient> ConnectAsync(HttpClient http)
    {
        var transport = new HttpClientTransport(
            new HttpClientTransportOptions
            {
                Endpoint = new Uri(http.BaseAddress!, "/mcp"),
                TransportMode = HttpTransportMode.StreamableHttp,
            },
            http,
            ownsHttpClient: false);
        return await McpClient.CreateAsync(transport, cancellationToken: Ct);
    }

    public static Task<CallToolResult> CallAsync(this McpClient client, string tool, object arguments) =>
        client.CallToolAsync(
            tool,
            JsonSerializer.SerializeToElement(arguments).EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value),
            cancellationToken: Ct).AsTask();

    /// <summary>The structured content of a successful call.</summary>
    public static JsonElement Ok(this CallToolResult result)
    {
        Assert.True(result.IsError is not true, "Expected success but got: " + Text(result));
        return Assert.IsType<JsonElement>(result.StructuredContent);
    }

    /// <summary>The stable error code of a failed call.</summary>
    public static string? ErrorCode(this CallToolResult result)
    {
        Assert.True(result.IsError, "Expected an error but got: " + Text(result));
        return Assert.IsType<JsonElement>(result.StructuredContent).GetProperty("code").GetString();
    }

    public static string Text(this CallToolResult result) =>
        string.Join("\n", result.Content.OfType<TextContentBlock>().Select(b => b.Text));
}
