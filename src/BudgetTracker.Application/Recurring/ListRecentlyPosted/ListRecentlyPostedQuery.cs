using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Recurring.ListRecentlyPosted;

/// <summary>Confirmed occurrences on or after <c>since</c>, newest first, with their template and transaction.</summary>
public sealed record ListRecentlyPostedQuery(Guid HouseholdId, DateOnly Since) : IQuery<Result<IReadOnlyList<RecentlyPostedItem>>>;
