namespace BudgetTracker.Api.Http;

/// <summary>Stable machine-readable error codes. Additions are non-breaking; renames are breaking.</summary>
public static class ProblemCodes
{
    public const string Malformed = "request.malformed";
    public const string ValidationFailed = "validation.failed";
    public const string Unauthenticated = "auth.unauthenticated";
    public const string NotFound = "resource.not-found";
    public const string RateLimited = "rate-limit.exceeded";
    public const string ServerError = "server.error";

    /// <summary>The generic code for a status when no specific one was set (framework-produced responses).</summary>
    public static string DefaultForStatus(int status) => status switch
    {
        400 => Malformed,
        401 => Unauthenticated,
        403 => "forbidden",
        404 => NotFound,
        409 => "conflict",
        422 => ValidationFailed,
        429 => RateLimited,
        _ => ServerError,
    };
}
