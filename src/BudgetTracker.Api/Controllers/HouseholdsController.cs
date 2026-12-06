using BudgetTracker.Api.Filters;
using BudgetTracker.Api.Http;
using BudgetTracker.Application.Households;
using BudgetTracker.Application.Households.CreateHousehold;
using BudgetTracker.Application.Households.Invites;
using BudgetTracker.Application.Households.Invites.AcceptInvite;
using BudgetTracker.Application.Households.Invites.CreateInvite;
using BudgetTracker.Application.Households.Invites.ListPendingInvites;
using BudgetTracker.Application.Households.Invites.PreviewInvite;
using BudgetTracker.Application.Households.Invites.RevokeInvite;
using BudgetTracker.Application.Households.LeaveHousehold;
using BudgetTracker.Application.Households.ListHouseholds;
using BudgetTracker.Application.Households.ListPeople;
using BudgetTracker.Application.Households.RemoveMember;
using BudgetTracker.Application.Households.TransferAdmin;
using BudgetTracker.Application.Households.UpdateHouseholdSettings;
using Mediator;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace BudgetTracker.Api.Controllers;

/// <summary><c>IHouseholdRepository</c>. Every <c>{householdId}</c> route is membership-checked by <see cref="HouseholdMemberFilter"/>.</summary>
[Route(ApiRoutes.V1 + "/households")]
public sealed class HouseholdsController(ISender sender) : ApiControllerBase(sender)
{
    public sealed record NewHouseholdRequest(string Name, string Currency, int PeriodStartDay, string TimeZone);

    public sealed record HouseholdSettingsRequest(string Name, string Currency, int PeriodStartDay, string TimeZone, PermissionsResponse Permissions);

    public sealed record TransferAdminRequest(Guid ProfileId);

    public sealed record LeaveRequest(bool DeleteIfLast);

    [HttpGet]
    [ProducesResponseType<IReadOnlyList<HouseholdResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken ct) =>
        FromResult(await Sender.Send(new ListHouseholdsQuery(), ct));

    [HttpPost]
    [Idempotent]
    [ProducesResponseType<HouseholdResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(NewHouseholdRequest request, CancellationToken ct) =>
        CreatedAt(
            await Sender.Send(new CreateHouseholdCommand(request.Name, request.Currency, request.PeriodStartDay, request.TimeZone), ct),
            h => $"households/{h.Id}/settings");

    [HttpPut("{householdId:guid}/settings")]
    [ProducesResponseType<HouseholdResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateSettings(Guid householdId, HouseholdSettingsRequest request, CancellationToken ct) =>
        FromResult(await Sender.Send(
            new UpdateHouseholdSettingsCommand(householdId, request.Name, request.Currency, request.PeriodStartDay, request.TimeZone, request.Permissions),
            ct));

    [HttpGet("{householdId:guid}/people")]
    [ProducesResponseType<IReadOnlyList<HouseholdMemberResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> People(Guid householdId, CancellationToken ct) =>
        FromResult(await Sender.Send(new ListPeopleQuery(householdId), ct));

    [HttpDelete("{householdId:guid}/members/{profileId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> RemoveMember(Guid householdId, Guid profileId, CancellationToken ct) =>
        FromResult(await Sender.Send(new RemoveMemberCommand(householdId, profileId), ct));

    [HttpPost("{householdId:guid}/admin-transfer")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> TransferAdmin(Guid householdId, TransferAdminRequest request, CancellationToken ct) =>
        FromResult(await Sender.Send(new TransferAdminCommand(householdId, request.ProfileId), ct));

    [HttpPost("{householdId:guid}/leave")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Leave(Guid householdId, LeaveRequest request, CancellationToken ct) =>
        FromResult(await Sender.Send(new LeaveHouseholdCommand(householdId, request.DeleteIfLast), ct));

    [HttpGet("{householdId:guid}/invites")]
    [ProducesResponseType<IReadOnlyList<PendingInviteResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> PendingInvites(Guid householdId, CancellationToken ct) =>
        FromResult(await Sender.Send(new ListPendingInvitesQuery(householdId), ct));

    [HttpPost("{householdId:guid}/invites")]
    [Idempotent]
    [ProducesResponseType<CreatedInviteResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateInvite(Guid householdId, CancellationToken ct) =>
        CreatedAt(await Sender.Send(new CreateInviteCommand(householdId), ct), _ => $"households/{householdId}/invites");
}

/// <summary>Invite operations addressed by invite id or by the secret token (always in a body, never a URL).</summary>
[Route(ApiRoutes.V1 + "/invites")]
public sealed class InvitesController(ISender sender) : ApiControllerBase(sender)
{
    public sealed record InviteTokenRequest(string Token);

    [HttpDelete("{inviteId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Revoke(Guid inviteId, CancellationToken ct) =>
        FromResult(await Sender.Send(new RevokeInviteCommand(inviteId), ct));

    [HttpPost("preview")]
    [EnableRateLimiting(RateLimitPolicies.Invites)]
    [ProducesResponseType<InvitePreviewResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Preview(InviteTokenRequest request, CancellationToken ct) =>
        FromResult(await Sender.Send(new PreviewInviteQuery(request.Token), ct));

    [HttpPost("accept")]
    [EnableRateLimiting(RateLimitPolicies.Invites)]
    [ProducesResponseType<AcceptedInviteResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Accept(InviteTokenRequest request, CancellationToken ct) =>
        FromResult(await Sender.Send(new AcceptInviteCommand(request.Token), ct));
}
