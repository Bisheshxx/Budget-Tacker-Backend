using BudgetTracker.Api.Filters;
using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Goals;
using BudgetTracker.Application.Goals.CreateGoal;
using BudgetTracker.Application.Goals.DeleteGoal;
using BudgetTracker.Application.Goals.ListCurrentGoals;
using BudgetTracker.Application.Goals.ListGoalsPage;
using BudgetTracker.Application.Goals.ListPendingCelebrations;
using BudgetTracker.Application.Goals.MarkGoalsCelebrated;
using BudgetTracker.Application.Goals.UpdateGoal;
using BudgetTracker.Domain.Goals;
using Mediator;
using Microsoft.AspNetCore.Mvc;

namespace BudgetTracker.Api.Controllers;

/// <summary>
/// <c>IGoalRepository</c> (docs/endpoints.md section 16). User-scoped, not household-scoped: always the caller's own
/// goals, measured on their Personal household. Another user's goal id answers 404.
/// </summary>
[Route(ApiRoutes.V1 + "/goals")]
public sealed class GoalsController(ISender sender) : ApiControllerBase(sender)
{
    public sealed record NewGoalRequest(GoalCadence Cadence, int LimitCents, string RewardName, int RewardCents);

    public sealed record GoalTermsRequest(int LimitCents, string RewardName, int RewardCents);

    public sealed record CelebrationsRequest(IReadOnlyList<Guid> GoalIds);

    [HttpGet("current")]
    [ProducesResponseType<IReadOnlyList<CurrentGoalWindowResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Current(CancellationToken ct) =>
        FromResult(await Sender.Send(new ListCurrentGoalsQuery(), ct));

    [HttpGet]
    [ProducesResponseType<Page<GoalResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Page([FromQuery] int? limit, [FromQuery] string? cursor, CancellationToken ct) =>
        FromResult(await Sender.Send(new ListGoalsPageQuery(limit ?? Paging.DefaultLimit, cursor), ct));

    [HttpPost]
    [Idempotent]
    [ProducesResponseType<GoalResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(NewGoalRequest request, CancellationToken ct) =>
        CreatedAt(
            await Sender.Send(new CreateGoalCommand(request.Cadence, request.LimitCents, request.RewardName, request.RewardCents), ct),
            g => $"goals/{g.Id}");

    [HttpPatch("{goalId:guid}")]
    [ProducesResponseType<GoalResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid goalId, GoalTermsRequest request, CancellationToken ct) =>
        FromResult(await Sender.Send(new UpdateGoalCommand(goalId, request.LimitCents, request.RewardName, request.RewardCents), ct));

    [HttpDelete("{goalId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid goalId, CancellationToken ct) =>
        FromResult(await Sender.Send(new DeleteGoalCommand(goalId), ct));

    [HttpGet("pending-celebrations")]
    [ProducesResponseType<IReadOnlyList<GoalResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> PendingCelebrations(CancellationToken ct) =>
        FromResult(await Sender.Send(new ListPendingCelebrationsQuery(), ct));

    [HttpPost("celebrations")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Celebrate(CelebrationsRequest request, CancellationToken ct) =>
        FromResult(await Sender.Send(new MarkGoalsCelebratedCommand(request.GoalIds ?? []), ct));
}
