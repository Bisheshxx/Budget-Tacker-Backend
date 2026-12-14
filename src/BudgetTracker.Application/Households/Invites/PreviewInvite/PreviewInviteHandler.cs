using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Abstractions.Persistence;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.SharedKernel;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace BudgetTracker.Application.Households.Invites.PreviewInvite;

internal sealed class PreviewInviteHandler(IReadDb db, TimeProvider clock) : IQueryHandler<PreviewInviteQuery, Result<InvitePreviewResponse>>
{
    public async ValueTask<Result<InvitePreviewResponse>> Handle(PreviewInviteQuery query, CancellationToken cancellationToken)
    {
        var hash = SecureTokens.Hash(query.Token);
        var now = clock.GetUtcNow();
        var preview = await db.HouseholdInvites
            .Where(i => i.TokenHash == hash && i.UsedAt == null && i.RevokedAt == null && i.ExpiresAt > now)
            .Join(db.Households, i => i.HouseholdId, h => h.Id, (i, h) => new InvitePreviewResponse(
                h.Id,
                h.Settings.Name,
                db.Profiles.Where(p => p.Id == i.CreatedBy).Select(p => p.DisplayName ?? p.Email).FirstOrDefault(),
                i.ExpiresAt))
            .FirstOrDefaultAsync(cancellationToken);

        return preview is null ? HouseholdErrors.InviteInvalidOrExpired : preview;
    }
}
