using System.ComponentModel.DataAnnotations;
using BudgetTracker.Api.Controllers;
using BudgetTracker.Domain.SharedKernel;
using Mediator;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BudgetTracker.IntegrationTests.Infrastructure;

/// <summary>Registered only in the test host, to prove the controller base class behaves as documented.</summary>
[Route(ApiRoutes.V1 + "/_test")]
[AllowAnonymous]
public sealed class TestController(ISender sender) : ApiControllerBase(sender)
{
    public sealed record EchoRequest([Required, MinLength(3)] string Name, int Amount);

    [HttpPost("echo")]
    public IActionResult Echo([FromBody] EchoRequest request) => Ok(request);

    [HttpGet("result/{value:int}")]
    public IActionResult ResultOk(int value) => FromResult(Result.Success(value));

    [HttpGet("no-content")]
    public IActionResult NoContentResult() => FromResult(Result.Success());

    [HttpGet("fail/{type}")]
    public IActionResult Fail(ErrorType type) =>
        FromResult(Result.Failure<int>(new Error("test.failure", "That did not work.", type)));

    [HttpGet("boom")]
    public IActionResult Boom() =>
        throw new InvalidOperationException($"secret internals {Sender.GetHashCode()}");
}
