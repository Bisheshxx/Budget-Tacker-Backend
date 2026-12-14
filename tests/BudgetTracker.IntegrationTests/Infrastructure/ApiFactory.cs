using System.Collections.Concurrent;
using BudgetTracker.Application.Abstractions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace BudgetTracker.IntegrationTests.Infrastructure;

/// <summary>The real API against a real Postgres, with the clock pinned and email captured in memory.</summary>
public sealed class ApiFactory(
    string connectionString,
    IReadOnlyDictionary<string, string>? settings = null,
    Action<IServiceCollection>? configureServices = null) : WebApplicationFactory<Program>
{
    public const string AllowedOrigin = "http://localhost:3000";
    public const string PublicBaseUrl = "http://localhost";
    public const string SigningKey = "integration-tests-only-signing-key-0123456789";

    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 11, 17, 0, 0, 0, TimeSpan.Zero));

    public InMemoryEmailSender Emails { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", connectionString);
        builder.UseSetting("Cors:AllowedOrigins:0", AllowedOrigin);
        builder.UseSetting("Jwt:SigningKey", SigningKey);
        builder.UseSetting("App:FrontendBaseUrl", AllowedOrigin);
        builder.UseSetting("App:PublicBaseUrl", PublicBaseUrl);
        builder.UseSetting("RateLimits:AuthPerMinute", "100000");
        builder.UseSetting("RateLimits:InvitesPerMinute", "100000");
        builder.UseSetting("RateLimits:PerUserPerMinute", "100000");
        builder.UseSetting("Recurring:WorkerEnabled", "false");
        builder.UseSetting("GoalEmails:WorkerEnabled", "false");
        builder.UseSetting("LogFiles:Enabled", "false");
        builder.UseSetting("Mcp:AcceptApiTokens", "true");
        builder.UseSetting("Serilog:MinimumLevel:Default", "Warning");
        foreach (var (key, value) in settings ?? new Dictionary<string, string>())
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureServices(services =>
        {
            services.AddControllers().AddApplicationPart(typeof(TestController).Assembly);
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailSender>(Emails);
            configureServices?.Invoke(services);
        });
    }
}

/// <summary>Captures every email so tests can follow the links, as a user would.</summary>
public sealed class InMemoryEmailSender : IEmailSender
{
    private readonly ConcurrentQueue<EmailMessage> _sent = new();

    public IReadOnlyList<EmailMessage> Sent => [.. _sent];

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        _sent.Enqueue(message);
        return Task.CompletedTask;
    }

    public IReadOnlyList<EmailMessage> To(string address) =>
        _sent.Where(m => string.Equals(m.To, address, StringComparison.OrdinalIgnoreCase)).ToList();
}
