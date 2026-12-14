using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using BudgetTracker.Api.Http;
using BudgetTracker.Application.Realtime;
using BudgetTracker.Application.Realtime.StreamHouseholdChanges;
using Mediator;
using Microsoft.AspNetCore.Mvc;

namespace BudgetTracker.Api.Controllers;

/// <summary>
/// Realtime: <c>household.changed</c> hints as Server-Sent Events. The browser's <c>EventSource</c> cannot send an
/// Authorization header and there are no cookies, so clients read it with <c>fetch</c> streaming and the bearer token.
/// </summary>
[Route(ApiRoutes.V1 + "/households/{householdId:guid}/events")]
public sealed class EventsController(ISender sender) : ApiControllerBase(sender)
{
    [HttpGet]
    [Produces("text/event-stream")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IResult> Stream(Guid householdId, CancellationToken ct)
    {
        var result = await Sender.Send(new StreamHouseholdChangesQuery(householdId), ct);
        return result.IsFailure
            ? result.Error.ToProblem()
            : TypedResults.ServerSentEvents(ToSse(result.Value, ct));
    }

    private static async IAsyncEnumerable<SseItem<object>> ToSse(
        IAsyncEnumerable<RealtimeEvent> events,
        [EnumeratorCancellation] CancellationToken ct)
    {
        await foreach (var e in events.WithCancellation(ct))
        {
            yield return new SseItem<object>(e.Change ?? (object)new { }, e.Type);
        }
    }
}
