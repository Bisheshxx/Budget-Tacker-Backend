using System.Globalization;
using BudgetTracker.Application.Abstractions;
using BudgetTracker.Domain.Goals;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.Profiles;
using BudgetTracker.Domain.SharedKernel;
using BudgetTracker.Domain.Transactions;
using BudgetTracker.Infrastructure.Identity;
using BudgetTracker.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BudgetTracker.Infrastructure.Goals;

public sealed class GoalEmailOptions
{
    public const string Section = "GoalEmails";

    public bool WorkerEnabled { get; set; } = true;

    public int SweepIntervalMinutes { get; set; } = 60;
}

/// <summary>
/// Sends the opt-in "you met your goal" email (docs/endpoints.md section 16). Sweeps hourly, because a window ends
/// at each Personal household's own midnight. A goal qualifies once its window has ended in that zone, at most
/// <see cref="RecentDays"/> days ago (so switching the setting on never mails old goals), when it is met at that
/// moment, its owner has the setting on and a confirmed email, and it hasn't been sent yet. Each goal is claimed
/// (<c>notified_at</c>) before sending, so it is sent at most once, even with several instances; a failed send
/// releases the claim for the next sweep. Missed goals get nothing.
/// </summary>
public sealed partial class GoalCongratulationWorker(
    IServiceScopeFactory scopes,
    IOptions<GoalEmailOptions> options,
    IOptions<AppLinkOptions> links,
    TimeProvider clock,
    ILogger<GoalCongratulationWorker> logger) : BackgroundService
{
    public const int RecentDays = 7;

    /// <summary>Arbitrary but fixed, and different from the recurring sweep's key.</summary>
    private const long SweepLockKey = 0x6275_6467_6574_0002;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.WorkerEnabled)
        {
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(1, options.Value.SweepIntervalMinutes)), clock);
        do
        {
            try
            {
                await SweepAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogSweepFailed(ex);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>One pass; returns how many emails were sent. Public so tests can sweep without waiting for the timer.</summary>
    public async Task<int> SweepAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            var acquired = await db.Database
                .SqlQuery<bool>($"SELECT pg_try_advisory_lock({SweepLockKey}) AS \"Value\"")
                .SingleAsync(cancellationToken);
            if (!acquired)
            {
                return 0;
            }

            try
            {
                return await SendDueAsync(db, scope.ServiceProvider.GetRequiredService<IEmailSender>(), cancellationToken);
            }
            finally
            {
                await db.Database
                    .SqlQuery<bool>($"SELECT pg_advisory_unlock({SweepLockKey}) AS \"Value\"")
                    .SingleAsync(CancellationToken.None);
            }
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    private async Task<int> SendDueAsync(AppDbContext db, IEmailSender email, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();

        // A cheap pre-filter on UTC dates (every zone is within a day of UTC); the exact check is per zone below.
        var utcToday = DateOnly.FromDateTime(now.UtcDateTime);
        var earliestEnd = utcToday.AddDays(-RecentDays - 1);
        var latestEnd = utcToday.AddDays(1);

        var candidates = await (
                from g in db.Set<Goal>().AsNoTracking()
                join p in db.Set<UserProfile>() on g.UserId equals p.Id
                join u in db.Users on g.UserId equals u.Id
                join h in db.Set<Household>() on (Guid?)g.UserId equals h.PersonalOwnerId
                where g.NotifiedAt == null && g.WindowEnd >= earliestEnd && g.WindowEnd <= latestEnd
                    && p.GoalEmailsEnabled && u.EmailConfirmed && u.Email != null
                select new { Goal = g, u.Email, HouseholdId = h.Id, h.Settings.Currency, h.Settings.TimeZone })
            .ToListAsync(cancellationToken);

        var sent = 0;
        foreach (var c in candidates)
        {
            var today = HouseholdCalendar.Today(now, c.TimeZone);
            if (today < c.Goal.WindowEnd || c.Goal.WindowEnd < today.AddDays(-RecentDays))
            {
                continue;
            }

            var goal = c.Goal;
            var spent = await db.Set<Transaction>()
                .Where(t => t.HouseholdId == c.HouseholdId && t.Type == TransactionType.Expense
                    && t.TransactionDate >= goal.WindowStart && t.TransactionDate < goal.WindowEnd)
                .SumAsync(t => (long)t.AmountCents, cancellationToken);
            if (!goal.IsMet(spent))
            {
                continue;
            }

            var claimed = await db.Set<Goal>()
                .Where(g => g.Id == goal.Id && g.NotifiedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(g => g.NotifiedAt, now), cancellationToken);
            if (claimed == 0)
            {
                continue;
            }

            try
            {
                await email.SendAsync(Compose(c.Email!, goal, spent, c.Currency), cancellationToken);
                sent++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogSendFailed(ex, goal.Id);
                await db.Set<Goal>()
                    .Where(g => g.Id == goal.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(g => g.NotifiedAt, (DateTimeOffset?)null), CancellationToken.None);
            }
        }

        LogSweep(sent > 0 ? LogLevel.Information : LogLevel.Debug, sent);
        return sent;
    }

    private EmailMessage Compose(string to, Goal goal, long spentCents, string currency)
    {
        var cadence = goal.Cadence switch
        {
            GoalCadence.Monthly => "monthly",
            GoalCadence.HalfYearly => "half-yearly",
            _ => "yearly",
        };
        var lastDay = goal.WindowEnd.AddDays(-1);
        var spare = goal.LimitCents - spentCents;
        var goalsLink = $"{links.Value.FrontendBaseUrl.TrimEnd('/')}/goals";

        var body =
            $"Well done! You met your {cadence} goal.\n\n" +
            $"From {Day(goal.WindowStart)} to {Day(lastDay)} you spent {Money(spentCents, currency)}, " +
            $"under your {Money(goal.LimitCents, currency)} limit with {Money(spare, currency)} to spare. " +
            $"That leaves room for your reward: {goal.RewardName} ({Money(goal.RewardCents, currency)}).\n\n" +
            $"See your goals: {goalsLink}\n\n" +
            "You get this email because goal emails are on in Settings. You can turn them off there at any time.\n";

        return new EmailMessage(to, $"You met your {cadence} goal", body);
    }

    private static string Day(DateOnly date) => date.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);

    private static string Money(long cents, string currency) =>
        $"{currency} {(cents / 100m).ToString("#,##0.00", CultureInfo.InvariantCulture)}";

    [LoggerMessage(Message = "Goal email sweep: sent {Sent}.")]
    private partial void LogSweep(LogLevel level, int sent);

    [LoggerMessage(Level = LogLevel.Error, Message = "Goal email for goal {GoalId} failed; it will be retried on the next sweep.")]
    private partial void LogSendFailed(Exception ex, Guid goalId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Goal email sweep failed; retrying on the next tick.")]
    private partial void LogSweepFailed(Exception ex);
}
