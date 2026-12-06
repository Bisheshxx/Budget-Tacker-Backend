using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Abstractions.Persistence;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.SharedKernel;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace BudgetTracker.Application.Households.Queries;

/// <summary>Someone who is, or was, in a household: only what authorship needs.</summary>
public sealed record HouseholdMemberResponse(
    Guid ProfileId,
    string? DisplayName,
    string? AvatarUrl,
    string Role,
    DateTimeOffset JoinedAt,
    DateTimeOffset? LeftAt);

// ---- list mine --------------------------------------------------------------

/// <summary>Every household the caller is an active member of, with their role.</summary>
public sealed record ListHouseholdsQuery : IQuery<Result<IReadOnlyList<HouseholdResponse>>>;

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

// ---- people -----------------------------------------------------------------

/// <summary>Current and former members, one row per person (their latest membership), so entries keep an author.</summary>
public sealed record ListPeopleQuery(Guid HouseholdId) : IQuery<Result<IReadOnlyList<HouseholdMemberResponse>>>;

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
