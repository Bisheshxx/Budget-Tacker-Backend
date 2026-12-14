using BudgetTracker.Domain.SharedKernel;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace BudgetTracker.Api.Http;

/// <summary>Turns a use-case <see cref="Error"/> into a problem+json response with its stable code.</summary>
public static class ErrorResults
{
    public static int StatusFor(ErrorType type) => type switch
    {
        ErrorType.Validation => StatusCodes.Status422UnprocessableEntity,
        ErrorType.Malformed => StatusCodes.Status400BadRequest,
        ErrorType.Unauthenticated => StatusCodes.Status401Unauthorized,
        ErrorType.Forbidden => StatusCodes.Status403Forbidden,
        ErrorType.NotFound => StatusCodes.Status404NotFound,
        ErrorType.Conflict => StatusCodes.Status409Conflict,
        ErrorType.RateLimited => StatusCodes.Status429TooManyRequests,
        _ => StatusCodes.Status500InternalServerError,
    };

    /// <summary>For minimal-API style handlers (the /v1 fallback).</summary>
    public static IResult ToProblem(this Error error)
    {
        var extensions = new Dictionary<string, object?> { ["code"] = error.Code };
        if (error.Errors is not null)
        {
            extensions["errors"] = error.Errors;
        }

        return Results.Problem(statusCode: StatusFor(error.Type), detail: error.Detail, extensions: extensions);
    }

    /// <summary>For controllers and MVC filters. Adds traceId through the standard ProblemDetailsFactory.</summary>
    public static ObjectResult ToActionResult(this Error error, HttpContext httpContext)
    {
        var status = StatusFor(error.Type);
        var factory = httpContext.RequestServices.GetRequiredService<ProblemDetailsFactory>();
        var problem = factory.CreateProblemDetails(httpContext, status, detail: error.Detail);

        problem.Extensions["code"] = error.Code;
        if (error.Errors is not null)
        {
            problem.Extensions["errors"] = error.Errors;
        }

        if (error.RetryAfterSeconds is { } retryAfter)
        {
            httpContext.Response.Headers.RetryAfter = retryAfter.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        var result = new ObjectResult(problem) { StatusCode = status };
        result.ContentTypes.Add("application/problem+json");
        return result;
    }
}
