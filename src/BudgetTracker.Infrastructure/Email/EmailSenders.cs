using BudgetTracker.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BudgetTracker.Infrastructure.Email;

public sealed class EmailOptions
{
    public const string Section = "Email";

    /// <summary><c>file</c> (development: writes each email to a folder) or <c>none</c> (not delivered; Q13 pending).</summary>
    public string Sender { get; set; } = "none";

    /// <summary>Where the file sender writes. Defaults to a folder under the system temp directory.</summary>
    public string? Directory { get; set; }
}

/// <summary>
/// Development: each email becomes a .txt file you can open to click the link. The log line names the file and
/// never contains the link, because links carry tokens and tokens never go in a log.
/// </summary>
internal sealed partial class FileEmailSender(IOptions<EmailOptions> options, TimeProvider clock, ILogger<FileEmailSender> logger)
    : IEmailSender
{
    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        var folder = options.Value.Directory ?? Path.Combine(Path.GetTempPath(), "budget-tracker-emails");
        System.IO.Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, $"{clock.GetUtcNow():yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.txt");
        await File.WriteAllTextAsync(path, $"To: {message.To}\nSubject: {message.Subject}\n\n{message.TextBody}\n", cancellationToken);
        LogWritten(message.Subject, path);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Email \"{Subject}\" written to {Path}")]
    private partial void LogWritten(string subject, string path);
}

/// <summary>No provider configured yet (Q13: Gmail SMTP, wired later). Emails are dropped with a warning.</summary>
internal sealed partial class UnconfiguredEmailSender(ILogger<UnconfiguredEmailSender> logger) : IEmailSender
{
    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        LogDropped(message.Subject);
        return Task.CompletedTask;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "No email provider is configured; \"{Subject}\" was not delivered")]
    private partial void LogDropped(string subject);
}
