using BudgetTracker.Api.Http;
using BudgetTracker.Domain.SharedKernel;
using Mediator;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BudgetTracker.Api.Controllers;

/// <summary>
/// Base for every API controller: JSON-only and a single place that maps a use-case <see cref="Result"/> to HTTP.
/// Every action requires a bearer token unless it says <c>[AllowAnonymous]</c>.
/// Each derived controller declares its full route, starting with <see cref="ApiRoutes.V1"/>
/// (MVC does not combine a <c>[Route]</c> on a base class with one on the derived class).
/// Controllers stay thin: bind the request, send one command or query through <see cref="Sender"/>, map the result.
/// There are no views; this is the controller half of MVC only.
/// </summary>
[ApiController]
[Authorize]
public abstract class ApiControllerBase(ISender sender) : ControllerBase
{
    protected ISender Sender { get; } = sender;

    protected ObjectResult ProblemFor(Error error) => error.ToActionResult(HttpContext);

    /// <summary>Failure becomes problem+json; success runs <paramref name="onSuccess"/> or returns 204.</summary>
    protected IActionResult FromResult(Result result, Func<IActionResult>? onSuccess = null) =>
        result.IsFailure ? ProblemFor(result.Error) : onSuccess?.Invoke() ?? NoContent();

    /// <summary>Failure becomes problem+json; success runs <paramref name="onSuccess"/> or returns 200 with the value.</summary>
    protected IActionResult FromResult<T>(Result<T> result, Func<T, IActionResult>? onSuccess = null) =>
        result.IsFailure
            ? ProblemFor(result.Error)
            : onSuccess is null ? Ok(result.Value) : onSuccess(result.Value);

    /// <summary>201 with a Location under /v1.</summary>
    protected IActionResult CreatedAt<T>(Result<T> result, Func<T, string> path) =>
        FromResult(result, value => Created($"/{ApiRoutes.V1}/{path(value)}", value));
}

/// <summary>Route prefixes shared by controllers, e.g. <c>[Route(ApiRoutes.V1 + "/households")]</c>.</summary>
public static class ApiRoutes
{
    public const string V1 = "v1";
}
