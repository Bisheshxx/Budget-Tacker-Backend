using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Abstractions.Persistence;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.SharedKernel;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace BudgetTracker.Application.Households.Invites.ListPendingInvites;

internal sealed class ListPendingInvitesHandler(
    IReadDb db,
    Abstractions.Authorization.IHouseholdAccess access,
    ICurrentUser user,
    TimeProvider clock) : IQueryHandler<ListPendingInvitesQuery, Result<IReadOnlyList<PendingInviteResponse>>>
{
    public async ValueTask<Result<IReadOnlyList<PendingInviteResponse>>> Handle(ListPendingInvitesQuery query, CancellationToken cancellationToken)
    {
        var membership = await access.FindAsync(query.HouseholdId, cancellationToken);
        if (membership is null)
        {
            return HouseholdErrors.NotAMember;
        }

        var now = clock.GetUtcNow();
        var actor = user.Id;
        var isAdmin = membership.Role == HouseholdRole.Admin;
        List<PendingInviteResponse> invites = await db.HouseholdInvites
            .Where(i => i.HouseholdId == query.HouseholdId && i.UsedAt == null && i.RevokedAt == null && i.ExpiresAt > now)
            .Where(i => isAdmin || i.CreatedBy == actor)
            .OrderBy(i => i.CreatedAt)
            .Select(i => new PendingInviteResponse(i.Id, i.CreatedAt, i.ExpiresAt))
            .ToListAsync(cancellationToken);
        return invites;
    }
}
