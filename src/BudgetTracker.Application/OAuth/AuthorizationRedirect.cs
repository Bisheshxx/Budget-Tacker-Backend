namespace BudgetTracker.Application.OAuth;

/// <summary>Where the browser goes next: the client's redirect URI with a code, or with an error.</summary>
public sealed record AuthorizationRedirect(string RedirectTo);
