using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Abstractions.Persistence;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.SharedKernel;
using FluentValidation;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace BudgetTracker.Application.Households.Invites;

public sealed record CreatedInviteResponse(Guid Id, string Token, DateTimeOffset ExpiresAt);

public sealed record PendingInviteResponse(Guid Id, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt);

public sealed record InvitePreviewResponse(Guid HouseholdId, string HouseholdName, string? InvitedBy, DateTimeOffset ExpiresAt);

public sealed record AcceptedInviteResponse(Guid HouseholdId);

// ---- create -----------------------------------------------------------------

/// <summary>Admin, or anyone when the invite toggle is on. The token is returned once; only its hash is stored.</summary>
public sealed record CreateInviteCommand(Guid HouseholdId) : ICommand<Result<CreatedInviteResponse>>;

internal sealed class CreateInviteHandler(IHouseholdRepository households, ICurrentUser user, TimeProvider clock)
    : ICommandHandler<CreateInviteCommand, Result<CreatedInviteResponse>>
{
    public async ValueTask<Result<CreatedInviteResponse>> Handle(CreateInviteCommand command, CancellationToken cancellationToken)
    {
        var household = await households.GetAsync(command.HouseholdId, cancellationToken);
        if (household is null)
        {
            return HouseholdErrors.NotAMember;
        }

        var token = SecureTokens.New();
        var invite = household.CreateInvite(user.Id, SecureTokens.Hash(token), clock.GetUtcNow());
        return invite.IsFailure
            ? invite.Error
            : new CreatedInviteResponse(invite.Value.Id, token, invite.Value.ExpiresAt);
    }
}

// ---- revoke -----------------------------------------------------------------

/// <summary>The Admin may revoke any invite; anyone else only their own. Invisible invites are a 404.</summary>
public sealed record RevokeInviteCommand(Guid InviteId) : ICommand<Result>;

internal sealed class RevokeInviteHandler(IHouseholdRepository households, ICurrentUser user, TimeProvider clock)
    : ICommandHandler<RevokeInviteCommand, Result>
{
    public async ValueTask<Result> Handle(RevokeInviteCommand command, CancellationToken cancellationToken)
    {
        var household = await households.GetByInviteIdAsync(command.InviteId, cancellationToken);
        if (household?.ActiveMember(user.Id) is null)
        {
            return Result.Failure(HouseholdErrors.InviteNotFound);
        }

        return household.RevokeInvite(user.Id, command.InviteId, clock.GetUtcNow());
    }
}

// ---- accept -----------------------------------------------------------------

public sealed record AcceptInviteCommand(string Token) : ICommand<Result<AcceptedInviteResponse>>;

internal sealed class AcceptInviteValidator : AbstractValidator<AcceptInviteCommand>
{
    public AcceptInviteValidator() => RuleFor(x => x.Token).NotEmpty().MaximumLength(200);
}

internal sealed class AcceptInviteHandler(IHouseholdRepository households, ICurrentUser user, TimeProvider clock)
    : ICommandHandler<AcceptInviteCommand, Result<AcceptedInviteResponse>>
{
    public async ValueTask<Result<AcceptedInviteResponse>> Handle(AcceptInviteCommand command, CancellationToken cancellationToken)
    {
        var household = await households.GetByInviteTokenHashAsync(SecureTokens.Hash(command.Token), cancellationToken);
        if (household is null)
        {
            return HouseholdErrors.InviteInvalidOrExpired;
        }

        var accepted = household.AcceptInvite(SecureTokens.Hash(command.Token), user.Id, clock.GetUtcNow());
        return accepted.IsFailure ? accepted.Error : new AcceptedInviteResponse(household.Id);
    }
}

// ---- preview ----------------------------------------------------------------

/// <summary>What the join screen shows before the user commits. The token travels in a body, never a URL.</summary>
public sealed record PreviewInviteQuery(string Token) : IQuery<Result<InvitePreviewResponse>>;

internal sealed class PreviewInviteValidator : AbstractValidator<PreviewInviteQuery>
{
    public PreviewInviteValidator() => RuleFor(x => x.Token).NotEmpty().MaximumLength(200);
}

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

// ---- list pending -----------------------------------------------------------

/// <summary>Unused, unrevoked, unexpired. The Admin sees all; a Contributor sees their own.</summary>
public sealed record ListPendingInvitesQuery(Guid HouseholdId) : IQuery<Result<IReadOnlyList<PendingInviteResponse>>>;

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
