namespace BudgetTracker.Application.OAuth;

/// <summary>What the consent page shows: which client is asking, and where the answer will go.</summary>
public sealed record AuthorizationDetails(string ClientId, string? ClientName, string RedirectUri, string Resource);
