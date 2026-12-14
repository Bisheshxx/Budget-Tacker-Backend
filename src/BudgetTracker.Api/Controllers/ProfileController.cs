using BudgetTracker.Application.Profile;
using BudgetTracker.Application.Profile.GetProfile;
using BudgetTracker.Application.Profile.UpdateProfile;
using Mediator;
using Microsoft.AspNetCore.Mvc;

namespace BudgetTracker.Api.Controllers;

/// <summary><c>IProfileRepository</c>: always the caller's own profile.</summary>
[Route(ApiRoutes.V1 + "/profile")]
public sealed class ProfileController(ISender sender) : ApiControllerBase(sender)
{
    public sealed record ProfileUpdateRequest(
        string? DisplayName,
        string Currency,
        int BudgetPeriodStartDay,
        int MonthlyBudgetTargetCents,
        DateTimeOffset? OnboardingCompletedAt,
        bool? GoalEmailsEnabled = null);

    [HttpGet]
    [ProducesResponseType<UserProfileResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(CancellationToken ct) =>
        FromResult(await Sender.Send(new GetProfileQuery(), ct));

    [HttpPatch]
    [ProducesResponseType<UserProfileResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(ProfileUpdateRequest request, CancellationToken ct) =>
        FromResult(await Sender.Send(
            new UpdateProfileCommand(
                request.DisplayName,
                request.Currency,
                request.BudgetPeriodStartDay,
                request.MonthlyBudgetTargetCents,
                request.OnboardingCompletedAt,
                request.GoalEmailsEnabled),
            ct));
}
