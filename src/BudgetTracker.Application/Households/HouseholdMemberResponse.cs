namespace BudgetTracker.Application.Households;

/// <summary>Someone who is, or was, in a household: only what authorship needs.</summary>
public sealed record HouseholdMemberResponse(
    Guid ProfileId,
    string? DisplayName,
    string? AvatarUrl,
    string Role,
    DateTimeOffset JoinedAt,
    DateTimeOffset? LeftAt);
