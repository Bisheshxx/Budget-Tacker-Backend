namespace BudgetTracker.Application.Abstractions;

/// <summary>An email ready to send. Bodies are plain text; links point at the frontend.</summary>
public sealed record EmailMessage(string To, string Subject, string TextBody);

/// <summary>
/// Sends email. Development logs it, tests capture it in memory, production uses a real provider (Q13: Gmail SMTP,
/// not wired yet). Implementations must never log a token outside development.
/// </summary>
public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken);
}

/// <summary>A hint that some of a household's data changed. The client refetches; it never trusts this as data.</summary>
public sealed record HouseholdChanged(Guid HouseholdId, IReadOnlyList<string> Resources);

/// <summary>Resource names in <see cref="HouseholdChanged"/>.</summary>
public static class ChangedResources
{
    public const string Transactions = "transactions";
    public const string Categories = "categories";
    public const string Recurring = "recurring";
    public const string Members = "members";
    public const string Settings = "settings";
}

/// <summary>The in-process change stream behind the realtime endpoint.</summary>
public interface IHouseholdChangeFeed
{
    void Publish(HouseholdChanged change);

    /// <summary>Starts receiving at once (no change published after this call is missed). Dispose to stop.</summary>
    HouseholdSubscription Subscribe(Guid householdId);
}

/// <summary>One open subscription: read hints from <see cref="Reader"/>; dispose to unsubscribe.</summary>
public sealed class HouseholdSubscription(System.Threading.Channels.ChannelReader<HouseholdChanged> reader, Action unsubscribe) : IDisposable
{
    public System.Threading.Channels.ChannelReader<HouseholdChanged> Reader { get; } = reader;

    public void Dispose() => unsubscribe();
}
