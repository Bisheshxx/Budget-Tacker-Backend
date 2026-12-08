namespace BudgetTracker.Application.OAuth;

/// <summary>The parameters of an authorization request, as the client sent them to <c>/oauth/authorize</c>.</summary>
public sealed record AuthorizationRequest(
    string? ResponseType,
    string? ClientId,
    string? RedirectUri,
    string? CodeChallenge,
    string? CodeChallengeMethod,
    string? State,
    string? Scope,
    string? Resource);
