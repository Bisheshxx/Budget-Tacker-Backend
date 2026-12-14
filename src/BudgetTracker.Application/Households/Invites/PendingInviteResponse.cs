namespace BudgetTracker.Application.Households.Invites;

public sealed record PendingInviteResponse(Guid Id, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt);
