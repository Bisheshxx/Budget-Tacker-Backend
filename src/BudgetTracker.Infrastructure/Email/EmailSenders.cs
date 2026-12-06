using BudgetTracker.Application.Abstractions;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BudgetTracker.Infrastructure.Email;

public sealed class EmailOptions
{
    public const string Section = "Email";

    /// <summary>
    /// <c>smtp</c> (real delivery, Gmail by default), <c>file</c> (writes each email to a folder) or <c>none</c>
    /// (dropped with a warning).
    /// </summary>
    public string Sender { get; set; } = "none";

    /// <summary>Where the file sender writes. Defaults to a folder under the system temp directory.</summary>
    public string? Directory { get; set; }

    /// <summary>The sender address recipients see. With Gmail it must be the account itself or one of its "Send mail as" aliases.</summary>
    public string FromAddress { get; set; } = string.Empty;

    public string FromName { get; set; } = "Budget Tracker";

    public SmtpSettings Smtp { get; set; } = new();

    public bool SmtpConfigured =>
        !string.IsNullOrWhiteSpace(Smtp.Host) && !string.IsNullOrWhiteSpace(Smtp.Username)
        && !string.IsNullOrWhiteSpace(Smtp.Password) && !string.IsNullOrWhiteSpace(FromAddress);
}

/// <summary>Defaults suit Gmail: STARTTLS on 587 with the account address and an app password (user-secrets locally).</summary>
public sealed class SmtpSettings
{
    public string Host { get; set; } = "smtp.gmail.com";

    public int Port { get; set; } = 587;

    public string Username { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;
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

/// <summary>
/// Real delivery over SMTP (Gmail by default). One connection per message: volumes are tiny (sign-up and reset
/// emails), and a fresh connection never trips over a server-side idle timeout. The log names the subject only,
/// never the recipient's link (links carry tokens).
/// </summary>
internal sealed partial class SmtpEmailSender(IOptions<EmailOptions> options, ILogger<SmtpEmailSender> logger) : IEmailSender
{
    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var mime = new MimeMessage();
        mime.From.Add(new MailboxAddress(settings.FromName, settings.FromAddress));
        mime.To.Add(MailboxAddress.Parse(message.To));
        mime.Subject = message.Subject;
        mime.Body = new TextPart("plain") { Text = message.TextBody };

        using var client = new SmtpClient();
        await client.ConnectAsync(settings.Smtp.Host, settings.Smtp.Port, SecureSocketOptions.StartTls, cancellationToken);
        await client.AuthenticateAsync(settings.Smtp.Username, settings.Smtp.Password.Replace(" ", string.Empty, StringComparison.Ordinal), cancellationToken);
        await client.SendAsync(mime, cancellationToken);
        await client.DisconnectAsync(quit: true, cancellationToken);
        LogSent(message.Subject);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Email \"{Subject}\" sent")]
    private partial void LogSent(string subject);
}
