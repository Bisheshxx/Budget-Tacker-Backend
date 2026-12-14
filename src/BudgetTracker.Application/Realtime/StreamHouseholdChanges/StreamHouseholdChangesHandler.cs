using System.Runtime.CompilerServices;
using BudgetTracker.Application.Abstractions;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Realtime.StreamHouseholdChanges;

internal sealed class StreamHouseholdChangesHandler(IHouseholdChangeFeed feed, TimeProvider clock)
    : IQueryHandler<StreamHouseholdChangesQuery, Result<IAsyncEnumerable<RealtimeEvent>>>
{
    public static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(25);

    public ValueTask<Result<IAsyncEnumerable<RealtimeEvent>>> Handle(StreamHouseholdChangesQuery query, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Result.Success(Stream(query.HouseholdId, CancellationToken.None)));

    private async IAsyncEnumerable<RealtimeEvent> Stream(Guid householdId, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var subscription = feed.Subscribe(householdId);
        yield return new RealtimeEvent(RealtimeEvent.Ready, null);

        // One pending read at a time; a heartbeat fires whenever the stream has been quiet for the interval.
        Task<bool>? read = null;
        while (true)
        {
            read ??= subscription.Reader.WaitToReadAsync(cancellationToken).AsTask();
            using var quiet = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var heartbeat = Task.Delay(HeartbeatInterval, clock, quiet.Token);

            if (await Task.WhenAny(read, heartbeat) != read)
            {
                yield return new RealtimeEvent(RealtimeEvent.Heartbeat, null);
                continue;
            }

            await quiet.CancelAsync();
            var open = await read;
            read = null;
            if (!open)
            {
                yield break;
            }

            while (subscription.Reader.TryRead(out var change))
            {
                yield return new RealtimeEvent(RealtimeEvent.Changed, change);
            }
        }
    }
}
