using System.Globalization;
using Microsoft.IdentityModel.JsonWebTokens;
using Serilog;
using Serilog.Configuration;
using Serilog.Events;
using Serilog.Formatting.Compact;

namespace BudgetTracker.Api.Http;

/// <summary>
/// Serilog for every log in the API. Levels come from the <c>Serilog</c> section; output goes to the console
/// (readable text) and, when <c>LogFiles:Enabled</c>, to rolling JSON files. A file rolls at midnight or when it
/// reaches <c>FileSizeLimitMB</c>, and files older than <c>RetainedDays</c> or beyond the newest
/// <c>RetainedFileCount</c> are deleted, so disk use stays under roughly size x count.
/// Repeated warnings and errors are collapsed by <see cref="RepeatSuppressingSink"/> (<c>LogRepeats</c> section).
/// Never log tokens, passwords or email links; request logs record the path only, never the query string.
/// </summary>
public static class ApiLogging
{
    private const string ConsoleTemplate = "[{Timestamp:HH:mm:ss} {Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}";

    public static IServiceCollection AddApiLogging(this IServiceCollection services) =>
        services.AddSerilog((provider, logger) =>
        {
            var configuration = provider.GetRequiredService<IConfiguration>();
            var files = configuration.GetSection("LogFiles").Get<LogFileOptions>() ?? new LogFileOptions();
            var repeats = configuration.GetSection("LogRepeats").Get<RepeatOptions>() ?? new RepeatOptions();
            var contentRoot = provider.GetRequiredService<IHostEnvironment>().ContentRootPath;

            logger
                .ReadFrom.Configuration(configuration)
                .Enrich.FromLogContext();

            void Outputs(LoggerSinkConfiguration to)
            {
                to.Console(outputTemplate: ConsoleTemplate, formatProvider: CultureInfo.InvariantCulture);
                if (files.Enabled)
                {
                    to.File(
                        new CompactJsonFormatter(),
                        Path.Combine(contentRoot, files.Path),
                        rollingInterval: RollingInterval.Day,
                        fileSizeLimitBytes: files.FileSizeLimitMB * 1024L * 1024L,
                        rollOnFileSizeLimit: true,
                        retainedFileCountLimit: files.RetainedFileCount,
                        retainedFileTimeLimit: TimeSpan.FromDays(files.RetainedDays));
                }
            }

            if (repeats.Enabled)
            {
                // Log timing follows the real clock, not the app's (tests pin that one).
                logger.WriteTo.Sink(LoggerSinkConfiguration.Wrap(sink => new RepeatSuppressingSink(sink, repeats, TimeProvider.System), Outputs));
            }
            else
            {
                Outputs(logger.WriteTo);
            }
        });

    /// <summary>One line per request: method, path (no query string), status, duration, and the user when signed in.</summary>
    public static IApplicationBuilder UseApiRequestLogging(this IApplicationBuilder app) =>
        app.UseSerilogRequestLogging(options =>
        {
            // This host's logger, not the static Log.Logger (which another host in the same process may replace).
            options.Logger = app.ApplicationServices.GetRequiredService<Serilog.ILogger>();
            options.GetLevel = (http, _, exception) =>
                exception is not null || http.Response.StatusCode >= 500 ? LogEventLevel.Error
                : http.Request.Path.StartsWithSegments("/health") ? LogEventLevel.Verbose
                : LogEventLevel.Information;
            options.EnrichDiagnosticContext = (diagnostics, http) =>
            {
                if (http.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value is { } userId)
                {
                    diagnostics.Set("UserId", userId);
                }
            };
        });
}

public sealed class LogFileOptions
{
    public bool Enabled { get; init; } = true;

    /// <summary>Relative to the content root. The date (and a sequence number after a size roll) goes before the extension.</summary>
    public string Path { get; init; } = "logs/api-.log";

    public int FileSizeLimitMB { get; init; } = 10;

    public int RetainedDays { get; init; } = 14;

    public int RetainedFileCount { get; init; } = 31;
}
