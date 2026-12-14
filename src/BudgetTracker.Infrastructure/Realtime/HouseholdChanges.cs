using System.Collections.Concurrent;
using System.Threading.Channels;
using BudgetTracker.Application.Abstractions;
using BudgetTracker.Domain.Categories;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.Recurring;
using BudgetTracker.Domain.Transactions;
using Microsoft.EntityFrameworkCore;

namespace BudgetTracker.Infrastructure.Realtime;

/// <summary>
/// In-process fan-out of <see cref="HouseholdChanged"/> hints to open realtime streams. One instance only (the
/// host keeps one always running); several instances would need Postgres LISTEN/NOTIFY behind this interface.
/// Slow subscribers drop old hints rather than blocking writers: a hint only triggers a refetch.
/// </summary>
public sealed class InMemoryHouseholdChangeFeed : IHouseholdChangeFeed
{
    private readonly ConcurrentDictionary<Guid, ConcurrentDictionary<Guid, Channel<HouseholdChanged>>> _subscribers = new();

    public void Publish(HouseholdChanged change)
    {
        if (_subscribers.TryGetValue(change.HouseholdId, out var channels))
        {
            foreach (var channel in channels.Values)
            {
                channel.Writer.TryWrite(change);
            }
        }
    }

    public HouseholdSubscription Subscribe(Guid householdId)
    {
        var id = Guid.NewGuid();
        var channel = Channel.CreateBounded<HouseholdChanged>(new BoundedChannelOptions(32) { FullMode = BoundedChannelFullMode.DropOldest });
        _subscribers.GetOrAdd(householdId, _ => new()).TryAdd(id, channel);
        return new HouseholdSubscription(channel.Reader, () =>
        {
            channel.Writer.TryComplete();
            if (_subscribers.TryGetValue(householdId, out var channels))
            {
                channels.TryRemove(id, out _);
            }
        });
    }
}

/// <summary>
/// Per-request (scoped): notes which households a save touched, and publishes the hints only once the data is
/// committed (or drops them on rollback), so a client never refetches before the change is visible.
/// </summary>
public sealed class ChangeCollector(IHouseholdChangeFeed feed)
{
    private readonly Dictionary<Guid, HashSet<string>> _pending = [];

    public void Add(Guid householdId, params string[] resources)
    {
        if (!_pending.TryGetValue(householdId, out var set))
        {
            _pending[householdId] = set = [];
        }

        set.UnionWith(resources);
    }

    internal async Task CollectAsync(DbContext db, CancellationToken cancellationToken)
    {
        var occurrenceTemplates = new List<Guid>();
        foreach (var entry in db.ChangeTracker.Entries().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
        {
            switch (entry.Entity)
            {
                case Transaction t:
                    Add(t.HouseholdId, ChangedResources.Transactions);
                    break;
                case Category { HouseholdId: { } household }:
                    Add(household, ChangedResources.Categories);
                    break;
                case RecurringTransaction r:
                    Add(r.HouseholdId, ChangedResources.Recurring);
                    break;
                case RecurringOccurrence o:
                    occurrenceTemplates.Add(o.RecurringTransactionId);
                    break;
                case HouseholdMember m:
                    Add(m.HouseholdId, ChangedResources.Members);
                    break;
                case HouseholdInvite i:
                    Add(i.HouseholdId, ChangedResources.Members);
                    break;
                case Household h:
                    Add(h.Id, ChangedResources.Settings);
                    break;
            }
        }

        if (occurrenceTemplates.Count > 0)
        {
            var households = await db.Set<RecurringTransaction>().AsNoTracking()
                .Where(r => occurrenceTemplates.Contains(r.Id))
                .Select(r => r.HouseholdId)
                .Distinct()
                .ToListAsync(cancellationToken);
            households.ForEach(h => Add(h, ChangedResources.Recurring, ChangedResources.Transactions));
        }
    }

    public void Flush()
    {
        foreach (var (household, resources) in _pending)
        {
            feed.Publish(new HouseholdChanged(household, resources.Order(StringComparer.Ordinal).ToList()));
        }

        _pending.Clear();
    }

    public void Discard() => _pending.Clear();
}
