using BudgetTracker.Api.Http;
using BudgetTracker.Application.OAuth;
using BudgetTracker.Application.OAuth.DecideAuthorization;
using BudgetTracker.Application.OAuth.GetAuthorization;
using Mediator;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace BudgetTracker.Api.Controllers;

/// <summary>
/// For the frontend's consent page (<c>/oauth/consent</c>), where the signed-in user approves or denies an OAuth
/// client such as Claude. The page relays the authorization request's parameters; the API validates them again and
/// always builds the URL the browser goes to next. Requires the app's own access token.
/// </summary>
[Route(ApiRoutes.V1 + "/auth/oauth")]
[EnableRateLimiting(RateLimitPolicies.Auth)]
public sealed class OAuthConsentController(ISender sender) : ApiControllerBase(sender)
{
    /// <summary>The authorization request's parameters, as the consent page received them (OAuth names, camelCased).</summary>
    public sealed record DecisionRequest(
        string? ResponseType,
        string? ClientId,
        string? RedirectUri,
        string? CodeChallenge,
        string? CodeChallengeMethod,
        string? State,
        string? Scope,
        string? Resource,
        bool Approve);

    /// <summary>Who is asking, for the consent page to show. Takes the authorization request's query parameters unchanged.</summary>
    [HttpGet("authorization")]
    [ProducesResponseType<AuthorizationDetails>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Details(
        [FromQuery(Name = "response_type")] string? responseType,
        [FromQuery(Name = "client_id")] string? clientId,
        [FromQuery(Name = "redirect_uri")] string? redirectUri,
        [FromQuery(Name = "code_challenge")] string? codeChallenge,
        [FromQuery(Name = "code_challenge_method")] string? codeChallengeMethod,
        [FromQuery(Name = "state")] string? state,
        [FromQuery(Name = "scope")] string? scope,
        [FromQuery(Name = "resource")] string? resource,
        CancellationToken ct) =>
        FromResult(await Sender.Send(
            new GetAuthorizationQuery(new AuthorizationRequest(responseType, clientId, redirectUri, codeChallenge, codeChallengeMethod, state, scope, resource)),
            ct));

    /// <summary>Approve (a code) or deny (<c>access_denied</c>). The browser then navigates to <c>redirectTo</c>.</summary>
    [HttpPost("authorizations")]
    [ProducesResponseType<AuthorizationRedirect>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Decide(DecisionRequest request, CancellationToken ct)
    {
        var result = await Sender.Send(
            new DecideAuthorizationCommand(
                new AuthorizationRequest(
                    request.ResponseType,
                    request.ClientId,
                    request.RedirectUri,
                    request.CodeChallenge,
                    request.CodeChallengeMethod,
                    request.State,
                    request.Scope,
                    request.Resource),
                request.Approve),
            ct);
        return FromResult(result, value => OAuthResults.NoStore(HttpContext, Ok(value)));
    }
}
