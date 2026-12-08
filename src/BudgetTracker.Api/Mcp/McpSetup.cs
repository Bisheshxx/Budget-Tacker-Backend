using BudgetTracker.Api.Http;
using Microsoft.Extensions.Options;

namespace BudgetTracker.Api.Mcp;

public sealed class McpOptions
{
    public const string Section = "Mcp";

    /// <summary>
    /// Lets an ordinary API access token (from <c>/v1/auth/login</c>) call <c>/mcp</c>. For local use from Claude Code
    /// until OAuth exists; on in Development only.
    /// </summary>
    public bool AcceptApiTokens { get; set; }
}

/// <summary>
/// The MCP server, in-process at <c>/mcp</c> (Streamable HTTP, stateless). Tools are thin like controllers: check
/// membership through <see cref="McpAccess"/>, send one command or query, map the result with <see cref="McpResults"/>.
/// The actor is the bearer token's <c>sub</c>, as everywhere else.
/// </summary>
public static class McpSetup
{
    public const string Path = "/mcp";
    public const string Policy = "mcp";

    public static IServiceCollection AddBudgetMcp(this IServiceCollection services)
    {
        services.AddOptions<McpOptions>().BindConfiguration(McpOptions.Section);
        services.AddScoped<McpAccess>();
        services.AddScoped<IdempotentExecution>();

        services.AddAuthorizationBuilder().AddPolicy(Policy, policy => policy
            .RequireAuthenticatedUser()
            .RequireAssertion(context =>
                context.Resource is HttpContext http
                && http.RequestServices.GetRequiredService<IOptions<McpOptions>>().Value.AcceptApiTokens));

        services.AddMcpServer(options => options.ServerInfo = new() { Name = "budget-tracker", Version = "1.0.0" })
            .WithHttpTransport(options => options.Stateless = true)
            .WithTools<HouseholdTools>(McpResults.Json)
            .WithTools<CategoryTools>(McpResults.Json)
            .WithTools<TransactionTools>(McpResults.Json);
        return services;
    }

    public static IEndpointRouteBuilder MapBudgetMcp(this IEndpointRouteBuilder app)
    {
        app.MapMcp(Path).RequireAuthorization(Policy);
        return app;
    }
}
