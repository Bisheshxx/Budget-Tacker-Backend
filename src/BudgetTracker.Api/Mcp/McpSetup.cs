using BudgetTracker.Api.Http;
using BudgetTracker.Application.OAuth;
using BudgetTracker.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;

namespace BudgetTracker.Api.Mcp;

public sealed class McpOptions
{
    public const string Section = "Mcp";

    /// <summary>
    /// Lets an ordinary API access token (from <c>/v1/auth/login</c>) call <c>/mcp</c>, besides OAuth tokens. Handy
    /// for trying tools from Claude Code with a pasted token; on in Development only.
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

    /// <summary>RFC 9728 path-inserted metadata URL for the <c>/mcp</c> resource.</summary>
    public const string ResourceMetadataPath = "/.well-known/oauth-protected-resource/mcp";

    public static IServiceCollection AddBudgetMcp(this IServiceCollection services)
    {
        services.AddOptions<McpOptions>().BindConfiguration(McpOptions.Section);
        services.AddScoped<McpAccess>();
        services.AddScoped<IdempotentExecution>();

        // OAuth tokens (audience = the MCP resource) always; the app's own tokens only when AcceptApiTokens is on.
        services.AddAuthorizationBuilder().AddPolicy(Policy, policy => policy
            .RequireAuthenticatedUser()
            .RequireAssertion(context =>
            {
                if (context.Resource is not HttpContext http)
                {
                    return false;
                }

                var services = http.RequestServices;
                return context.User.HasClaim(JwtRegisteredClaimNames.Aud, services.GetRequiredService<IOAuthServer>().McpResource)
                    || (services.GetRequiredService<IOptions<McpOptions>>().Value.AcceptApiTokens
                        && context.User.HasClaim(JwtRegisteredClaimNames.Aud, services.GetRequiredService<IOptions<JwtOptions>>().Value.Audience));
            }));

        // A 401 from /mcp points the client at the protected-resource metadata (RFC 9728), which leads to OAuth.
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .PostConfigure<IOAuthServer>((options, oauth) =>
            {
                options.Events ??= new JwtBearerEvents();
                var previous = options.Events.OnChallenge;
                options.Events.OnChallenge = async context =>
                {
                    await previous(context);
                    if (context.Handled || !context.Request.Path.StartsWithSegments(Path))
                    {
                        return;
                    }

                    context.HandleResponse();
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    context.Response.Headers.WWWAuthenticate =
                        $"Bearer resource_metadata=\"{oauth.Issuer}{ResourceMetadataPath}\"";
                };
            });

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
