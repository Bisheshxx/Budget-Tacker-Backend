using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Households.Invites.ListPendingInvites;

/// <summary>Unused, unrevoked, unexpired. The Admin sees all; a Contributor sees their own.</summary>
public sealed record ListPendingInvitesQuery(Guid HouseholdId) : IQuery<Result<IReadOnlyList<PendingInviteResponse>>>;
