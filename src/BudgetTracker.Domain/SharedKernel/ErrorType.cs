namespace BudgetTracker.Domain.SharedKernel;

/// <summary>The kinds of failure a use case can report. The API layer maps each to an HTTP status.</summary>
public enum ErrorType
{
    Validation,
    Malformed,
    Unauthenticated,
    Forbidden,
    NotFound,
    Conflict,
    RateLimited,
    Unexpected,
}
