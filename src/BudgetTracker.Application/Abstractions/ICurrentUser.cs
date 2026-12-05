namespace BudgetTracker.Application.Abstractions;

/// <summary>The authenticated actor, taken from the token's <c>sub</c>. The only way a handler learns who is acting.</summary>
public interface ICurrentUser
{
    /// <summary>The caller's user id (same GUID as their profile id). Throws if the request is anonymous.</summary>
    Guid Id { get; }
}
