using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Abstractions.Persistence;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.SharedKernel;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace BudgetTracker.Application.Households.ListHouseholds;

internal sealed class ListHouseholdsHandler(IReadDb db, ICurrentUser user)
    : IQueryHandler<ListHouseholdsQuery, Result<IReadOnlyList<HouseholdResponse>>>
{
    public async ValueTask<Result<IReadOnlyList<HouseholdResponse>>> Handle(ListHouseholdsQuery query, CancellationToken cancellationToken)
    {
        var actor = user.Id;
        List<HouseholdResponse> households = await db.HouseholdMembers
            .Where(m => m.ProfileId == actor && m.LeftAt == null)
            .Join(db.Households, m => m.HouseholdId, h => h.Id, (m, h) => new { m, h })
            .OrderByDescending(x => x.h.PersonalOwnerId != null)
            .ThenBy(x => x.h.Settings.Name)
            .Select(x => new HouseholdResponse(
                x.h.Id,
                x.h.Settings.Name,
                x.h.PersonalOwnerId != null,
                x.h.Settings.Currency,
                x.h.Settings.PeriodStartDay,
                x.h.Settings.TimeZone,
                x.m.Role == HouseholdRole.Admin ? "admin" : "contributor",
                new PermissionsResponse(
                    x.h.Settings.Permissions.ContributorsCanEditOthers,
                    x.h.Settings.Permissions.ContributorsCanDeleteOthers,
                    x.h.Settings.Permissions.ContributorsCanManageCategories,
                    x.h.Settings.Permissions.ContributorsCanInvite)))
            .ToListAsync(cancellationToken);
        return households;
    }
}
