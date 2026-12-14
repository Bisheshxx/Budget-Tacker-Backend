namespace BudgetTracker.Application.Households.Invites;

public sealed record InvitePreviewResponse(Guid HouseholdId, string HouseholdName, string? InvitedBy, DateTimeOffset ExpiresAt);
