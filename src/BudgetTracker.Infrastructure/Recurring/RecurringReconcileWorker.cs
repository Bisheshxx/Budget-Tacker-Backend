using BudgetTracker.Application.Recurring;
using BudgetTracker.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BudgetTracker.Infrastructure.Recurring;

public sealed class RecurringOptions
{
    public const string Section = "Recurring";

    public bool WorkerEnabled { get; set; } = true;

    public int SweepIntervalMinutes { get; set; } = 60;
}

/// <summary>
/// The server-owned auto-posting: sweeps every household with an active template on a timer (hourly by default,
/// because "today" turns over at each household's own midnight). A Postgres advisory lock lets only one instance
/// sweep at a time; correctness never depends on it (the unique indexes do). One household failing never stops the
/// sweep. Not reachable over HTTP; it acts as the system, with no user.
/// </summary>
public sealed partial class RecurringReconcileWorker(
    IServiceScopeFactory scopes,
    IOptions<RecurringOptions> options,
    TimeProvider clock,
    ILogger<RecurringReconcileWorker> logger) : BackgroundService
{
    /// <summary>Arbitrary but fixed: the advisory lock key shared by every instance.</summary>
    private const long SweepLockKey = 0x6275_6467_6574_0001;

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

    /// <summary>One pass over every household. Public so tests can run a sweep without waiting for the timer.</summary>
    public async Task<ReconcileResponse> SweepAsync(CancellationToken cancellationToken)
    {
        await using var lockScope = scopes.CreateAsyncScope();
        var lockDb = lockScope.ServiceProvider.GetRequiredService<AppDbContext>();
        await lockDb.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            var acquired = await lockDb.Database
                .SqlQuery<bool>($"SELECT pg_try_advisory_lock({SweepLockKey}) AS \"Value\"")
                .SingleAsync(cancellationToken);
            if (!acquired)
            {
                return new ReconcileResponse(0, 0);
            }

            try
            {
                return await SweepHouseholdsAsync(lockScope.ServiceProvider, cancellationToken);
            }
            finally
            {
                await lockDb.Database
                    .SqlQuery<bool>($"SELECT pg_advisory_unlock({SweepLockKey}) AS \"Value\"")
                    .SingleAsync(CancellationToken.None);
            }
        }
        finally
        {
            await lockDb.Database.CloseConnectionAsync();
        }
    }

    private async Task<ReconcileResponse> SweepHouseholdsAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var households = await services.GetRequiredService<IOccurrencePoster>().HouseholdsWithActiveTemplatesAsync(cancellationToken);
        int posted = 0, duplicates = 0;
        foreach (var householdId in households)
        {
            try
            {
                // A fresh scope per household: one failure cannot poison the next.
                await using var scope = scopes.CreateAsyncScope();
                var result = await scope.ServiceProvider.GetRequiredService<IRecurringReconciler>()
                    .ReconcileHouseholdAsync(householdId, cancellationToken);
                posted += result.Posted;
                duplicates += result.SkippedAsDuplicate;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogHouseholdFailed(ex, householdId);
            }
        }

        // A sweep that posts nothing is routine (it runs hourly): keep it out of the default logs.
        LogSweep(posted > 0 ? LogLevel.Information : LogLevel.Debug, households.Count, posted, duplicates);
        return new ReconcileResponse(posted, duplicates);
    }

    [LoggerMessage(Message = "Recurring sweep: {Households} households, posted {Posted}, already posted {Duplicates}.")]
    private partial void LogSweep(LogLevel level, int households, int posted, int duplicates);

    [LoggerMessage(Level = LogLevel.Error, Message = "Recurring reconcile failed for household {HouseholdId}; continuing the sweep.")]
    private partial void LogHouseholdFailed(Exception ex, Guid householdId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Recurring sweep failed; retrying on the next tick.")]
    private partial void LogSweepFailed(Exception ex);
}
