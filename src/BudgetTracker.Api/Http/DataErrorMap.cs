namespace BudgetTracker.Api.Http;

/// <summary>
/// The HTTP status to frontend <c>DataError.code</c> table from the backend handoff (section 2, rule 5).
/// The frontend adapter applies the same mapping; this copy exists so the contract is tested here.
/// <c>network</c> is client-side only (no response) and never produced by the API.
/// </summary>
public static class DataErrorMap
{
    public static string FromStatus(int status) => status switch
    {
        400 or 422 => "invalid",
        401 => "unauthenticated",
        403 => "forbidden",
        404 => "not-found",
        409 => "conflict",
        429 => "rate-limited",
        _ => "unknown",
    };
}
