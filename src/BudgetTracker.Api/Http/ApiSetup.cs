using System.Globalization;
using System.Threading.RateLimiting;
using BudgetTracker.Application.OAuth;
using BudgetTracker.Domain.SharedKernel;
using BudgetTracker.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;

namespace BudgetTracker.Api.Http;

/// <summary>Rate-limit policy names (endpoints opt in with <c>[EnableRateLimiting]</c>).</summary>
public static class RateLimitPolicies
{
    /// <summary>Per client IP: sign-up, login, refresh, the email flows.</summary>
    public const string Auth = "auth";

    /// <summary>Per user: previewing and accepting invites (guessing tokens).</summary>
    public const string Invites = "invites";
}

public sealed class RateLimitOptions
{
    public const string Section = "RateLimits";

    public int AuthPerMinute { get; set; } = 20;

    public int InvitesPerMinute { get; set; } = 20;

    public int PerUserPerMinute { get; set; } = 600;
}

public static class ApiSetup
{
    /// <summary>
    /// JWT bearer only. Validates issuer, audience, signature and lifetime against the injected clock. Two audiences
    /// exist: the API's (the app's own sign-ins) and the MCP resource (OAuth clients such as Claude). The default
    /// policy, which every controller uses, accepts only the API audience, so an OAuth token cannot call <c>/v1</c>.
    /// </summary>
    public static IServiceCollection AddBearerAuthentication(this IServiceCollection services)
    {
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>, TimeProvider, IOAuthServer>((options, jwt, clock, oauth) =>
            {
                // Keep "sub" as "sub": the actor is read from it.
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = jwt.Value.Issuer,
                    ValidAudiences = [jwt.Value.Audience, oauth.McpResource],
                    IssuerSigningKey = jwt.Value.Key(),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    NameClaimType = JwtRegisteredClaimNames.Sub,
                    ClockSkew = TimeSpan.FromSeconds(30),
                    LifetimeValidator = (notBefore, expires, _, parameters) =>
                    {
                        var now = clock.GetUtcNow().UtcDateTime;
                        return (notBefore is null || notBefore.Value - parameters.ClockSkew <= now)
                            && expires is not null && now < expires.Value + parameters.ClockSkew;
                    },
                };
            });
        services.AddAuthorization();
        services.AddOptions<AuthorizationOptions>().Configure<IOptions<JwtOptions>>((options, jwt) =>
            options.DefaultPolicy = new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .RequireClaim(JwtRegisteredClaimNames.Aud, jwt.Value.Audience)
                .Build());
        return services;
    }

    public static IServiceCollection AddApiRateLimits(this IServiceCollection services)
    {
        services.AddOptions<RateLimitOptions>().BindConfiguration(RateLimitOptions.Section);
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, cancellationToken) =>
            {
                var retryAfter = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var wait) ? (int)Math.Ceiling(wait.TotalSeconds) : 60;
                var error = RateLimitErrors.Exceeded with
                {
                    RetryAfterSeconds = Math.Max(1, retryAfter),
                };
                var http = context.HttpContext;
                http.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                http.Response.Headers.RetryAfter = error.RetryAfterSeconds!.Value.ToString(CultureInfo.InvariantCulture);
                await error.ToProblem().ExecuteAsync(http);
            };

            options.AddPolicy(RateLimitPolicies.Auth, http => FixedWindow(
                $"auth:{http.Connection.RemoteIpAddress}",
                http.RequestServices.GetRequiredService<IOptions<RateLimitOptions>>().Value.AuthPerMinute));
            options.AddPolicy(RateLimitPolicies.Invites, http => FixedWindow(
                $"invites:{UserKey(http)}",
                http.RequestServices.GetRequiredService<IOptions<RateLimitOptions>>().Value.InvitesPerMinute));

            // A per-user (or per-IP when anonymous) fallback over everything.
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(http => FixedWindow(
                $"global:{UserKey(http)}",
                http.RequestServices.GetRequiredService<IOptions<RateLimitOptions>>().Value.PerUserPerMinute));
        });
        return services;
    }

    public static IServiceCollection AddApiOpenApi(this IServiceCollection services) =>
        services.AddOpenApi(options => options.AddDocumentTransformer<BearerSecurityTransformer>());

    private static RateLimitPartition<string> FixedWindow(string key, int permits) =>
        RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = Math.Max(1, permits),
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
        });

    private static string UserKey(HttpContext http) =>
        http.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value ?? $"ip:{http.Connection.RemoteIpAddress}";

    /// <summary>Adds the Bearer scheme so Scalar shows an Authorize box and generated clients know to send the token.</summary>
    private sealed class BearerSecurityTransformer : IOpenApiDocumentTransformer
    {
        public Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
        {
            document.Components ??= new OpenApiComponents();
            document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
            document.Components.SecuritySchemes["Bearer"] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                Description = "The access token from /v1/auth/login, /v1/auth/refresh or /v1/auth/confirm-email.",
            };
            document.Security ??= [];
            document.Security.Add(new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("Bearer", document)] = [] });
            return Task.CompletedTask;
        }
    }
}

public static class RateLimitErrors
{
    public static Error Exceeded { get; } =
        Error.RateLimited(ProblemCodes.RateLimited, "Too many requests. Please wait a moment and try again.");
}
