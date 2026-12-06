using BudgetTracker.Application.Abstractions.Persistence;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.SharedKernel;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace BudgetTracker.Application.Households.ListPeople;

internal sealed class ListPeopleHandler(IReadDb db) : IQueryHandler<ListPeopleQuery, Result<IReadOnlyList<HouseholdMemberResponse>>>
{
    public async ValueTask<Result<IReadOnlyList<HouseholdMemberResponse>>> Handle(ListPeopleQuery query, CancellationToken cancellationToken)
    {
        var rows = await db.HouseholdMembers
            .Where(m => m.HouseholdId == query.HouseholdId)
            .Join(db.Profiles, m => m.ProfileId, p => p.Id, (m, p) => new HouseholdMemberResponse(
                m.ProfileId,
                p.DisplayName,
                p.AvatarUrl,
                m.Role == HouseholdRole.Admin ? "admin" : "contributor",
                m.JoinedAt,
                m.LeftAt))
            .ToListAsync(cancellationToken);

        List<HouseholdMemberResponse> people = rows
            .GroupBy(r => r.ProfileId)
            .Select(g => g.OrderBy(r => r.LeftAt is null ? 1 : 0).ThenBy(r => r.JoinedAt).Last())
            .OrderBy(r => r.JoinedAt)
            .ToList();
        return people;
    }
}
