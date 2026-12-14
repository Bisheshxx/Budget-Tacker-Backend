namespace BudgetTracker.Application.OAuth;

/// <summary>A request that passed every check: safe to show for consent and to answer at its redirect URI.</summary>
public sealed record ValidatedAuthorization(OAuthClientInfo Client, string RedirectUri, string CodeChallenge, string Resource, string? State);
