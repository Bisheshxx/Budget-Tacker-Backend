using BudgetTracker.Application.OAuth;
using BudgetTracker.Infrastructure.Identity;
using Microsoft.Extensions.Options;

namespace BudgetTracker.Infrastructure.OAuth;

/// <summary><c>App:PublicBaseUrl</c>: the API's public origin as Claude reaches it (https in deployment).</summary>
public sealed class PublicUrlOptions
{
    public const string Section = "App";

    public string PublicBaseUrl { get; set; } = string.Empty;
}

internal sealed class OAuthServer(IOptions<PublicUrlOptions> publicUrl, IOptions<AppLinkOptions> links) : IOAuthServer
{
    public string Issuer { get; } = publicUrl.Value.PublicBaseUrl.TrimEnd('/');

    public string McpResource => Issuer + "/mcp";

    public string ConsentPageUrl { get; } = links.Value.FrontendBaseUrl.TrimEnd('/') + "/oauth/consent";
}
