using BudgetTracker.Application.OAuth;
using Mediator;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BudgetTracker.Api.Controllers;

/// <summary>
/// OAuth discovery: how an MCP client finds the authorization server. A 401 from <c>/mcp</c> names the protected
/// resource metadata (RFC 9728), which names this server, whose metadata (RFC 8414) lists the endpoints.
/// </summary>
[Route(".well-known")]
[AllowAnonymous]
public sealed class OAuthDiscoveryController(ISender sender, IOAuthServer server) : ApiControllerBase(sender)
{
    private static readonly string[] ResponseTypes = ["code"];
    private static readonly string[] GrantTypes = ["authorization_code", "refresh_token"];
    private static readonly string[] ChallengeMethods = [OAuthRules.ChallengeMethod];
    private static readonly string[] ClientAuthMethods = ["none", "client_secret_post", "client_secret_basic"];
    private static readonly string[] BearerMethods = ["header"];

    /// <summary>Authorization server metadata (RFC 8414).</summary>
    [HttpGet("oauth-authorization-server")]
    public IActionResult AuthorizationServer() => Ok(new Dictionary<string, object>
    {
        ["issuer"] = server.Issuer,
        ["authorization_endpoint"] = server.Issuer + "/oauth/authorize",
        ["token_endpoint"] = server.Issuer + "/oauth/token",
        ["registration_endpoint"] = server.Issuer + "/oauth/register",
        ["response_types_supported"] = ResponseTypes,
        ["grant_types_supported"] = GrantTypes,
        ["code_challenge_methods_supported"] = ChallengeMethods,
        ["token_endpoint_auth_methods_supported"] = ClientAuthMethods,
        ["authorization_response_iss_parameter_supported"] = true,
    });

    /// <summary>
    /// Protected resource metadata (RFC 9728) for <c>/mcp</c>, at the path-inserted location the 401 challenge names
    /// (<c>McpSetup.ResourceMetadataPath</c>) and at the plain one some clients try first.
    /// </summary>
    [HttpGet("oauth-protected-resource/mcp")]
    [HttpGet("oauth-protected-resource")]
    public IActionResult ProtectedResource() => Ok(new Dictionary<string, object>
    {
        ["resource"] = server.McpResource,
        ["authorization_servers"] = new[] { server.Issuer },
        ["bearer_methods_supported"] = BearerMethods,
        ["resource_name"] = "Budget Tracker",
    });
}
