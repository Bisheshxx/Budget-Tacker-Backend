namespace BudgetTracker.Application.Households.Invites;

public sealed record CreatedInviteResponse(Guid Id, string Token, DateTimeOffset ExpiresAt);
