using System.Security.Cryptography;
using BudgetTracker.Api.Filters;
using BudgetTracker.Api.Http;
using BudgetTracker.Api.Mcp;
using BudgetTracker.Application;
using BudgetTracker.Application.Abstractions;
using BudgetTracker.Domain.SharedKernel;
using BudgetTracker.Infrastructure;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// Serilog: console plus rolling, size- and age-capped JSON files (LogFiles section).
builder.Services.AddApiLogging();

// Development needs no secret setup: without a configured key, tokens are signed with a per-process random key
// (sessions end when the API restarts). Every other environment must configure Jwt:SigningKey.
if (builder.Environment.IsDevelopment() && string.IsNullOrEmpty(builder.Configuration["Jwt:SigningKey"]))
{
    builder.Configuration["Jwt:SigningKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
}

// Controllers (no views). One JSON policy for controllers and minimal handlers alike.
builder.Services.ConfigureHttpJsonOptions(o => JsonDefaults.Apply(o.SerializerOptions));
builder.Services
    .AddControllers(options => options.Filters.Add<HouseholdMemberFilter>())
    .AddJsonOptions(o => JsonDefaults.Apply(o.JsonSerializerOptions))
    .ConfigureApiBehaviorOptions(options =>
        options.InvalidModelStateResponseFactory = context =>
        {
            // Unparseable JSON is a malformed request; a parseable body that fails binding or validation is a 422.
            var errors = context.ModelState
                .Where(entry => entry.Value is { Errors.Count: > 0 })
                .ToDictionary(
                    entry => entry.Key,
                    entry => entry.Value!.Errors.Select(e => string.IsNullOrEmpty(e.ErrorMessage) ? "Invalid value." : e.ErrorMessage).ToArray());

            // The JSON input formatter reports parse and type errors under a JSON path ('$', '$.amount'); binding errors never use one.
            var malformed = errors.Keys.Any(key => key.StartsWith('$'));
            var error = malformed
                ? Error.Malformed(ProblemCodes.Malformed, "The request body is not valid JSON.")
                : Error.Validation(ProblemCodes.ValidationFailed, "Some fields are not valid.", errors);

            return error.ToActionResult(context.HttpContext);
        });

// Errors: everything becomes problem+json with a stable `code` and the trace id.
builder.Services.AddProblemDetails(o => o.CustomizeProblemDetails = ctx =>
{
    var problem = ctx.ProblemDetails;
    problem.Extensions.TryAdd("code", ProblemCodes.DefaultForStatus(problem.Status ?? ctx.HttpContext.Response.StatusCode));
    problem.Extensions["traceId"] = System.Diagnostics.Activity.Current?.Id ?? ctx.HttpContext.TraceIdentifier;
    // RFC 9457 `instance`: the request path only, never the query string (emailed-link tokens must not echo back).
    problem.Instance ??= ctx.HttpContext.Request.Path.Value;
});
builder.Services.AddExceptionHandler<ApiExceptionHandler>();

// CORS: a plain origin allow-list. No credentials, ever (tokens travel in the Authorization header).
builder.Services.AddCors();
builder.Services.AddOptions<CorsOptions>().Configure<IConfiguration>((options, config) =>
{
    var origins = config.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
    options.AddDefaultPolicy(policy =>
    {
        if (origins.Length > 0)
        {
            policy.WithOrigins(origins);
        }

        policy
            .WithMethods("GET", "POST", "PUT", "PATCH", "DELETE")
            .WithHeaders("Authorization", "Content-Type", "Idempotency-Key")
            .WithExposedHeaders("Location", "Retry-After", "Idempotent-Replayed")
            .SetPreflightMaxAge(TimeSpan.FromMinutes(10));
    });
});

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();
builder.Services.AddBearerAuthentication();
builder.Services.AddGoogleSignIn(builder.Configuration);
builder.Services.AddApiRateLimits();

builder.Services.AddApplication();
builder.Services.AddInfrastructure();
builder.Services.AddApiOpenApi();

// MCP at /mcp: the same use cases and access rules as the REST API, for Claude (docs/endpoints.md, MCP section).
builder.Services.AddBudgetMcp();

var app = builder.Build();

// Outermost, so it sees the final status (including 500s written by the exception handler).
app.UseApiRequestLogging();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseCors();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

app.MapControllers();
app.MapBudgetMcp();

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });

if (app.Configuration.GetValue("OpenApi:Enabled", true))
{
    app.MapOpenApi("/openapi/v1.json");

    // Interactive API reference over the same document. Bearer auth is entered in the UI; no cookies involved.
    app.MapScalarApiReference("/scalar", options => options
        .WithTitle("Budget Tracker API")
        .AddDocument("v1", routePattern: "/openapi/v1.json"));
}

// Unknown /v1 routes get a proper problem instead of an empty 404.
app.MapFallback("/v1/{**path}", () => Error.NotFound(ProblemCodes.NotFound, "That endpoint does not exist.").ToProblem());

app.Run();

public partial class Program;
