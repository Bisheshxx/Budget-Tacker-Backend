using BudgetTracker.Domain.SharedKernel;

namespace BudgetTracker.Domain.Households;

/// <summary>
/// A shared ledger (UI name: group) and the consistency boundary for its members and invites. Protects:
/// exactly one active Admin; one active membership per person; a Personal household can't be left, deleted
/// or invited into; <c>periodStartDay</c> 1..28; a valid IANA zone; invites are single-use, 7 days, hash-only.
/// Authorization of *entries* (transactions, categories, templates) lives in <see cref="HouseholdPolicy"/>.
/// </summary>
public sealed class Household : AggregateRoot<Guid>
{
    private readonly List<HouseholdMember> _members = [];
    private readonly List<HouseholdInvite> _invites = [];

    private Household()
    {
    }

    private Household(Guid id, HouseholdSettings settings, Guid? personalOwnerId, DateTimeOffset now)
        : base(id)
    {
        Settings = settings;
        PersonalOwnerId = personalOwnerId;
        CreatedAt = now;
    }

    public HouseholdSettings Settings { get; private set; } = null!;

    /// <summary>Set (and unique) for a Personal household, null for a group.</summary>
    public Guid? PersonalOwnerId { get; private set; }

    public bool IsPersonal => PersonalOwnerId is not null;

    public DateTimeOffset CreatedAt { get; private set; }

    public IReadOnlyCollection<HouseholdMember> Members => _members;

    public IReadOnlyCollection<HouseholdInvite> Invites => _invites;

    // ---- creation ----------------------------------------------------------

    public static Result<Household> CreateGroup(Guid id, Guid creator, HouseholdSettings settings, DateTimeOffset now) =>
        Create(id, creator, settings, personalOwnerId: null, now);

    public static Result<Household> CreatePersonal(Guid id, Guid owner, HouseholdSettings settings, DateTimeOffset now) =>
        Create(id, owner, settings, personalOwnerId: owner, now);

    private static Result<Household> Create(Guid id, Guid admin, HouseholdSettings settings, Guid? personalOwnerId, DateTimeOffset now)
    {
        var invalid = Validate(settings);
        if (invalid is not null)
        {
            return invalid;
        }

        var household = new Household(id, settings, personalOwnerId, now);
        household._members.Add(new HouseholdMember(id, admin, HouseholdRole.Admin, now));
        return household;
    }

    // ---- lookups -----------------------------------------------------------

    public HouseholdMember? ActiveMember(Guid profileId) =>
        _members.FirstOrDefault(m => m.ProfileId == profileId && m.IsActive);

    // ---- settings ----------------------------------------------------------

    public Result UpdateSettings(Guid actor, HouseholdSettings settings)
    {
        var admin = RequireAdmin(actor);
        if (admin.IsFailure)
        {
            return admin;
        }

        var invalid = Validate(settings);
        if (invalid is not null)
        {
            return Result.Failure(invalid);
        }

        Settings = settings;
        return Result.Success();
    }

    // ---- members -----------------------------------------------------------

    /// <summary>Adds an active Contributor. Production joins go through <see cref="AcceptInvite"/>.</summary>
    public Result AddMember(Guid profileId, DateTimeOffset now)
    {
        if (IsPersonal)
        {
            return Result.Failure(HouseholdErrors.PersonalProtected);
        }

        if (ActiveMember(profileId) is not null)
        {
            return Result.Failure(HouseholdErrors.AlreadyMember);
        }

        _members.Add(new HouseholdMember(Id, profileId, HouseholdRole.Contributor, now));
        return Result.Success();
    }

    public Result RemoveMember(Guid actor, Guid target, DateTimeOffset now)
    {
        var admin = RequireAdmin(actor);
        if (admin.IsFailure)
        {
            return admin;
        }

        if (target == actor)
        {
            return Result.Failure(HouseholdErrors.UseLeave);
        }

        var member = ActiveMember(target);
        if (member is null)
        {
            return Result.Failure(HouseholdErrors.PersonNotMember);
        }

        member.End(now);
        return Result.Success();
    }

    public Result TransferAdmin(Guid actor, Guid target)
    {
        var admin = RequireAdmin(actor);
        if (admin.IsFailure)
        {
            return admin;
        }

        var next = ActiveMember(target);
        if (next is null)
        {
            return Result.Failure(HouseholdErrors.PersonNotMember);
        }

        if (target == actor)
        {
            return Result.Success();
        }

        next.Role = HouseholdRole.Admin;
        admin.Value.Role = HouseholdRole.Contributor;
        return Result.Success();
    }

    /// <summary>
    /// Ends the caller's membership. An Admin leaving hands the role to the longest-standing member. The last
    /// member out must confirm; the outcome then tells the caller to delete the whole household.
    /// </summary>
    public Result<LeaveOutcome> Leave(Guid actor, bool deleteIfLast, DateTimeOffset now)
    {
        if (IsPersonal)
        {
            return HouseholdErrors.PersonalProtected;
        }

        var me = ActiveMember(actor);
        if (me is null)
        {
            return HouseholdErrors.NotAMember;
        }

        var others = _members.Where(m => m.IsActive && m != me).ToList();
        if (others.Count == 0)
        {
            return deleteIfLast ? LeaveOutcome.HouseholdDeleted : HouseholdErrors.LastMemberNeedsConfirm;
        }

        if (me.Role == HouseholdRole.Admin)
        {
            others.MinBy(m => m.JoinedAt)!.Role = HouseholdRole.Admin;
            me.Role = HouseholdRole.Contributor;
        }

        me.End(now);
        return LeaveOutcome.Left;
    }

    // ---- invites -----------------------------------------------------------

    public Result<HouseholdInvite> CreateInvite(Guid actor, string tokenHash, DateTimeOffset now)
    {
        var member = ActiveMember(actor);
        if (member is null)
        {
            return HouseholdErrors.NotAMember;
        }

        if (IsPersonal)
        {
            return HouseholdErrors.PersonalProtected;
        }

        if (!HouseholdPolicy.CanInvite(member.Role, Settings.Permissions))
        {
            return HouseholdErrors.InviteNotAllowed;
        }

        var invite = new HouseholdInvite(Id, tokenHash, actor, now);
        _invites.Add(invite);
        return invite;
    }

    /// <summary>Invites the caller may see: unused, unrevoked, unexpired. Admin sees all; a Contributor their own.</summary>
    public Result<IReadOnlyList<HouseholdInvite>> PendingInvitesFor(Guid actor, DateTimeOffset now)
    {
        var member = ActiveMember(actor);
        if (member is null)
        {
            return HouseholdErrors.NotAMember;
        }

        IReadOnlyList<HouseholdInvite> pending = _invites
            .Where(i => i.IsUsable(now) && (member.Role == HouseholdRole.Admin || i.CreatedBy == actor))
            .OrderBy(i => i.CreatedAt)
            .ToList();
        return Result.Success(pending);
    }

    /// <summary>The Admin may revoke any invite; anyone else only the ones they created.</summary>
    public Result RevokeInvite(Guid actor, Guid inviteId, DateTimeOffset now)
    {
        var member = ActiveMember(actor);
        if (member is null)
        {
            return Result.Failure(HouseholdErrors.NotAMember);
        }

        var invite = _invites.FirstOrDefault(i => i.Id == inviteId && i.UsedAt is null && i.RevokedAt is null);
        if (invite is null)
        {
            return Result.Failure(HouseholdErrors.InviteNotFound);
        }

        if (member.Role != HouseholdRole.Admin && invite.CreatedBy != actor)
        {
            return Result.Failure(HouseholdErrors.InviteNotAllowed);
        }

        invite.Revoke(now);
        return Result.Success();
    }

    /// <summary>Joins as a Contributor and burns the invite. An existing member gets a conflict and the invite survives.</summary>
    public Result AcceptInvite(string tokenHash, Guid profileId, DateTimeOffset now)
    {
        var invite = _invites.FirstOrDefault(i => i.TokenHash == tokenHash && i.IsUsable(now));
        if (invite is null)
        {
            return Result.Failure(HouseholdErrors.InviteInvalidOrExpired);
        }

        var joined = AddMember(profileId, now);
        if (joined.IsFailure)
        {
            return joined;
        }

        invite.Use(profileId, now);
        return Result.Success();
    }

    // ---- helpers -----------------------------------------------------------

    private Result<HouseholdMember> RequireAdmin(Guid actor)
    {
        var member = ActiveMember(actor);
        if (member is null)
        {
            return HouseholdErrors.NotAMember;
        }

        return member.Role == HouseholdRole.Admin ? member : HouseholdErrors.AdminOnly;
    }

    private static Error? Validate(HouseholdSettings s)
    {
        if (string.IsNullOrWhiteSpace(s.TimeZone))
        {
            return HouseholdErrors.TimeZoneRequired;
        }

        if (!TimeZoneInfo.TryFindSystemTimeZoneById(s.TimeZone, out _))
        {
            return HouseholdErrors.TimeZoneUnknown;
        }

        if (s.PeriodStartDay is < 1 or > 28)
        {
            return HouseholdErrors.Invalid(nameof(HouseholdSettings.PeriodStartDay), "The period must start on a day from 1 to 28.");
        }

        return null;
    }
}
