namespace BudgetTracker.Domain.SharedKernel;

/// <summary>
/// A business failure: a stable dotted <see cref="Code"/> (registry in docs/endpoints.md section 11),
/// a sentence a user can read, its <see cref="Type"/>, and for validation the per-field messages.
/// </summary>
public sealed record Error(
    string Code,
    string Detail,
    ErrorType Type,
    IReadOnlyDictionary<string, string[]>? Errors = null)
{
    /// <summary>For rate limits and lockouts: how long the caller should wait (sent as <c>Retry-After</c>).</summary>
    public int? RetryAfterSeconds { get; init; }

    public static Error Validation(string code, string detail, IReadOnlyDictionary<string, string[]>? errors = null) =>
        new(code, detail, ErrorType.Validation, errors);

    public static Error Malformed(string code, string detail) => new(code, detail, ErrorType.Malformed);

    public static Error Unauthenticated(string code, string detail) => new(code, detail, ErrorType.Unauthenticated);

    public static Error Forbidden(string code, string detail) => new(code, detail, ErrorType.Forbidden);

    public static Error NotFound(string code, string detail) => new(code, detail, ErrorType.NotFound);

    public static Error Conflict(string code, string detail) => new(code, detail, ErrorType.Conflict);

    public static Error RateLimited(string code, string detail) => new(code, detail, ErrorType.RateLimited);

    public static Error Unexpected(string code, string detail) => new(code, detail, ErrorType.Unexpected);
}
