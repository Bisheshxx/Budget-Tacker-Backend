using System.Security.Claims;
using System.Text.Json;
using BudgetTracker.Application.Auth;
using BudgetTracker.Application.Auth.ExternalSignIn;
using Mediator;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authentication.OAuth;
using Microsoft.AspNetCore.WebUtilities;

namespace BudgetTracker.Api.Http;

/// <summary>
/// Google sign-in through ASP.NET Core's Google handler (authorization code + PKCE, state checked against a
/// correlation cookie). The handler never signs anyone in: when Google answers, <see cref="ExternalSignInCommand"/>
/// finds or creates the account and the browser is redirected to the frontend with a one-time code, which the
/// frontend trades for tokens at <c>POST /v1/auth/exchange</c>. The only cookie is the handler's transient
/// correlation cookie, scoped to the callback path; no session or auth cookie is ever set.
/// Registered only when <c>Authentication:Google:ClientId</c> and <c>ClientSecret</c> are configured.
/// </summary>
public static partial class GoogleSignIn
{
    public const string Scheme = GoogleDefaults.AuthenticationScheme;
    public const string CallbackPath = "/v1/auth/google/callback";
    public const string RedirectItem = "redirectTo";
    public const string TimeZoneItem = "timeZone";

    private const string SubjectClaim = "google:sub";
    private const string EmailClaim = "google:email";
    private const string VerifiedClaim = "google:email_verified";

    public static IServiceCollection AddGoogleSignIn(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<RedirectAllowList>();

        var section = configuration.GetSection("Authentication:Google");
        if (string.IsNullOrWhiteSpace(section["ClientId"]) || string.IsNullOrWhiteSpace(section["ClientSecret"]))
        {
            return services;
        }

        services.AddAuthentication().AddGoogle(Scheme, options =>
        {
            options.ClientId = section["ClientId"]!;
            options.ClientSecret = section["ClientSecret"]!;
            options.CallbackPath = CallbackPath;

            // Required by the handler but never reached: every outcome below ends with HandleResponse().
            options.SignInScheme = JwtBearerDefaults.AuthenticationScheme;
            options.SaveTokens = false;

            // The redirect back from Google is a top-level GET, which Lax cookies survive; Lax also works on http://localhost.
            options.CorrelationCookie.SameSite = SameSiteMode.Lax;
            options.CorrelationCookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;

            options.Events = new OAuthEvents
            {
                OnCreatingTicket = context =>
                {
                    var user = context.User;
                    context.Identity!.AddClaim(new Claim(SubjectClaim, Text(user, "sub") ?? Text(user, "id") ?? string.Empty));
                    context.Identity.AddClaim(new Claim(EmailClaim, Text(user, "email") ?? string.Empty));
                    context.Identity.AddClaim(new Claim(VerifiedClaim, (Flag(user, "email_verified") ?? Flag(user, "verified_email") ?? false) ? "true" : "false"));
                    return Task.CompletedTask;
                },
                OnTicketReceived = CompleteAsync,
                OnAccessDenied = context =>
                {
                    Redirect(context.HttpContext, context.Properties, "error", AuthErrors.ExternalLoginFailed.Code);
                    context.HandleResponse();
                    return Task.CompletedTask;
                },
                OnRemoteFailure = context =>
                {
                    Log(context.HttpContext).GoogleFailed(context.Failure?.GetType().Name ?? "unknown", context.Failure?.Message ?? string.Empty);
                    Redirect(context.HttpContext, context.Properties, "error", AuthErrors.ExternalLoginFailed.Code);
                    context.HandleResponse();
                    return Task.CompletedTask;
                },
            };
        });

        return services;
    }

    private static async Task CompleteAsync(TicketReceivedContext context)
    {
        var principal = context.Principal!;
        var login = new ExternalLogin(
            "Google",
            principal.FindFirstValue(SubjectClaim) ?? string.Empty,
            NullIfEmpty(principal.FindFirstValue(EmailClaim)),
            principal.FindFirstValue(VerifiedClaim) == "true");
        string? timeZone = null;
        context.Properties?.Items.TryGetValue(TimeZoneItem, out timeZone);

        var sender = context.HttpContext.RequestServices.GetRequiredService<ISender>();
        var result = await sender.Send(new ExternalSignInCommand(login, timeZone), context.HttpContext.RequestAborted);
        if (result.IsFailure)
        {
            Log(context.HttpContext).SignInRefused(result.Error.Code);
            Redirect(context.HttpContext, context.Properties, "error", AuthErrors.ExternalLoginFailed.Code);
        }
        else
        {
            Redirect(context.HttpContext, context.Properties, "code", result.Value);
        }

        context.HandleResponse();
    }

    /// <summary>Back to the frontend page that started the sign-in, checked against the allow-list once more.</summary>
    private static void Redirect(HttpContext http, AuthenticationProperties? properties, string key, string value)
    {
        var allowList = http.RequestServices.GetRequiredService<RedirectAllowList>();
        string? target = null;
        properties?.Items.TryGetValue(RedirectItem, out target);
        var destination = allowList.IsAllowed(target) ? target! : allowList.Fallback;
        http.Response.Redirect(QueryHelpers.AddQueryString(destination, key, value));
    }

    private static string? Text(JsonElement user, string name) =>
        user.ValueKind == JsonValueKind.Object && user.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static bool? Flag(JsonElement user, string name) =>
        user.ValueKind == JsonValueKind.Object && user.TryGetProperty(name, out var value)
            ? value.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.String => string.Equals(value.GetString(), "true", StringComparison.OrdinalIgnoreCase),
                _ => null,
            }
            : null;

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    private static ILogger Log(HttpContext http) => http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(GoogleSignIn).FullName!);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Google sign-in failed at the provider step: {Kind}: {Reason}")]
    private static partial void GoogleFailed(this ILogger logger, string kind, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "Google sign-in refused: {Code}")]
    private static partial void SignInRefused(this ILogger logger, string code);
}

/// <summary>
/// Where the API may send a browser: origins of the CORS allow-list plus the frontend base URL. A redirect target
/// must be an absolute http(s) URL on one of those origins, with no user info. Anything else is refused, so the
/// sign-in flow cannot be used as an open redirect.
/// </summary>
public sealed class RedirectAllowList
{
    private readonly HashSet<string> _origins = new(StringComparer.OrdinalIgnoreCase);

    public RedirectAllowList(IConfiguration configuration)
    {
        foreach (var origin in configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [])
        {
            if (Uri.TryCreate(origin, UriKind.Absolute, out var uri))
            {
                _origins.Add(Origin(uri));
            }
        }

        Fallback = configuration["App:FrontendBaseUrl"] ?? string.Empty;
        if (Uri.TryCreate(Fallback, UriKind.Absolute, out var frontend))
        {
            _origins.Add(Origin(frontend));
        }
    }

    /// <summary>Used when a callback cannot recover where the sign-in started.</summary>
    public string Fallback { get; }

    public bool IsAllowed(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
        && string.IsNullOrEmpty(uri.UserInfo)
        && _origins.Contains(Origin(uri));

    private static string Origin(Uri uri) => uri.GetLeftPart(UriPartial.Authority).TrimEnd('/');
}
