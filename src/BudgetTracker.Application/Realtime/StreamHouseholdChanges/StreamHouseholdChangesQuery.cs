using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Realtime.StreamHouseholdChanges;

/// <summary>
/// The household's change hints as a stream, for Server-Sent Events. Membership is checked when the stream opens
/// (the household filter); the hints carry no data, and every refetch is authorized on its own.
/// </summary>
public sealed record StreamHouseholdChangesQuery(Guid HouseholdId) : IQuery<Result<IAsyncEnumerable<RealtimeEvent>>>;
