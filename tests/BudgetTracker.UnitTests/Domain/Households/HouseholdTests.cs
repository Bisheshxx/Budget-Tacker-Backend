using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.SharedKernel;
using Xunit;

namespace BudgetTracker.UnitTests.Domain.Households;

public class HouseholdTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 29, 8, 0, 0, TimeSpan.Zero);

    private static readonly Guid Owner = Guid.CreateVersion7();

    private static HouseholdSettings Settings(string name = "Home") =>
        new(name, "NZD", 1, "Pacific/Auckland", Permissions.Defaults);

    private static Household NewGroup(Guid? admin = null) =>
        Household.CreateGroup(Guid.CreateVersion7(), admin ?? Owner, Settings(), T0).Value;

    private static Household NewPersonal() =>
        Household.CreatePersonal(Guid.CreateVersion7(), Owner, Settings("Personal"), T0).Value;

    // Joins someone at a later moment so "earliest joinedAt" is deterministic.
    private static Guid Join(Household h, int minutesAfter)
    {
        var id = Guid.CreateVersion7();
        h.AddMember(id, T0.AddMinutes(minutesAfter));
        return id;
    }

    // ---- creation ----------------------------------------------------------

    [Fact]
    public void A_new_group_has_its_creator_as_the_only_active_admin()
    {
        var h = NewGroup();

        var member = Assert.Single(h.Members);
        Assert.Equal(Owner, member.ProfileId);
        Assert.Equal(HouseholdRole.Admin, member.Role);
        Assert.True(member.IsActive);
        Assert.False(h.IsPersonal);
    }

    [Fact]
    public void A_personal_household_remembers_its_owner()
    {
        var h = NewPersonal();

        Assert.True(h.IsPersonal);
        Assert.Equal(Owner, h.PersonalOwnerId);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(29)]
    [InlineData(-1)]
    public void Period_start_day_must_be_1_to_28(int day)
    {
        var result = Household.CreateGroup(Guid.CreateVersion7(), Owner, Settings() with { PeriodStartDay = day }, T0);

        Assert.True(result.IsFailure);
        Assert.Equal("validation.failed", result.Error.Code);
    }

    [Fact]
    public void An_unknown_time_zone_is_refused()
    {
        var result = Household.CreateGroup(Guid.CreateVersion7(), Owner, Settings() with { TimeZone = "Mars/Olympus" }, T0);

        Assert.Equal("household.time-zone-unknown", result.Error?.Code);
    }

    [Fact]
    public void A_blank_time_zone_is_refused()
    {
        var result = Household.CreateGroup(Guid.CreateVersion7(), Owner, Settings() with { TimeZone = " " }, T0);

        Assert.Equal("household.time-zone-required", result.Error?.Code);
    }

    // ---- settings ----------------------------------------------------------

    [Fact]
    public void Only_the_admin_can_change_settings()
    {
        var h = NewGroup();
        var contributor = Join(h, 1);

        var result = h.UpdateSettings(contributor, Settings("Renamed"));

        Assert.Equal("household.admin-only", result.Error?.Code);
        Assert.Equal("Home", h.Settings.Name);
    }

    [Fact]
    public void A_non_member_cannot_change_settings()
    {
        var h = NewGroup();

        var result = h.UpdateSettings(Guid.CreateVersion7(), Settings("Renamed"));

        Assert.Equal("household.not-a-member", result.Error?.Code);
    }

    [Fact]
    public void The_admin_can_change_settings_and_toggles()
    {
        var h = NewGroup();
        var next = Settings("Renamed") with { Permissions = new Permissions(false, true, false, true) };

        var result = h.UpdateSettings(Owner, next);

        Assert.True(result.IsSuccess);
        Assert.Equal(next, h.Settings);
    }

    [Fact]
    public void Settings_changes_are_validated_like_creation()
    {
        var h = NewGroup();

        Assert.Equal("household.time-zone-unknown", h.UpdateSettings(Owner, Settings() with { TimeZone = "Nope/Nope" }).Error?.Code);
        Assert.Equal("validation.failed", h.UpdateSettings(Owner, Settings() with { PeriodStartDay = 31 }).Error?.Code);
    }

    // ---- members -----------------------------------------------------------

    [Fact]
    public void Joining_twice_is_refused()
    {
        var h = NewGroup();
        var person = Join(h, 1);

        var result = h.AddMember(person, T0.AddMinutes(2));

        Assert.Equal("household.already-member", result.Error?.Code);
    }

    [Fact]
    public void Nobody_can_join_a_personal_household()
    {
        var h = NewPersonal();

        var result = h.AddMember(Guid.CreateVersion7(), T0.AddMinutes(1));

        Assert.Equal("household.personal-protected", result.Error?.Code);
    }

    [Fact]
    public void A_former_member_can_rejoin_with_a_fresh_membership()
    {
        var h = NewGroup();
        var person = Join(h, 1);
        h.RemoveMember(Owner, person, T0.AddMinutes(2));

        var result = h.AddMember(person, T0.AddMinutes(3));

        Assert.True(result.IsSuccess);
        Assert.Single(h.Members, m => m.ProfileId == person && m.IsActive);
    }

    [Fact]
    public void Removing_a_member_soft_ends_their_membership()
    {
        var h = NewGroup();
        var person = Join(h, 1);

        var result = h.RemoveMember(Owner, person, T0.AddMinutes(5));

        Assert.True(result.IsSuccess);
        var gone = h.Members.Single(m => m.ProfileId == person);
        Assert.False(gone.IsActive);
        Assert.Equal(T0.AddMinutes(5), gone.LeftAt);
    }

    [Fact]
    public void Only_the_admin_can_remove_members()
    {
        var h = NewGroup();
        var a = Join(h, 1);
        var b = Join(h, 2);

        Assert.Equal("household.admin-only", h.RemoveMember(a, b, T0.AddMinutes(3)).Error?.Code);
    }

    [Fact]
    public void The_admin_cannot_remove_themselves()
    {
        var h = NewGroup();
        Join(h, 1);

        Assert.Equal("household.use-leave", h.RemoveMember(Owner, Owner, T0.AddMinutes(2)).Error?.Code);
    }

    [Fact]
    public void Removing_someone_who_is_not_an_active_member_is_refused()
    {
        var h = NewGroup();

        Assert.Equal("household.person-not-member", h.RemoveMember(Owner, Guid.CreateVersion7(), T0.AddMinutes(1)).Error?.Code);
    }

    // ---- admin transfer ----------------------------------------------------

    [Fact]
    public void Transferring_admin_swaps_the_roles_and_keeps_exactly_one_admin()
    {
        var h = NewGroup();
        var person = Join(h, 1);

        var result = h.TransferAdmin(Owner, person);

        Assert.True(result.IsSuccess);
        Assert.Equal(HouseholdRole.Contributor, h.Members.Single(m => m.ProfileId == Owner).Role);
        Assert.Equal(HouseholdRole.Admin, h.Members.Single(m => m.ProfileId == person).Role);
        Assert.Single(h.Members, m => m.IsActive && m.Role == HouseholdRole.Admin);
    }

    [Fact]
    public void Only_the_admin_can_transfer_admin()
    {
        var h = NewGroup();
        var a = Join(h, 1);
        var b = Join(h, 2);

        Assert.Equal("household.admin-only", h.TransferAdmin(a, b).Error?.Code);
    }

    [Fact]
    public void Admin_can_only_be_handed_to_an_active_member()
    {
        var h = NewGroup();
        var person = Join(h, 1);
        h.RemoveMember(Owner, person, T0.AddMinutes(2));

        Assert.Equal("household.person-not-member", h.TransferAdmin(Owner, person).Error?.Code);
        Assert.Equal("household.person-not-member", h.TransferAdmin(Owner, Guid.CreateVersion7()).Error?.Code);
    }

    // ---- leaving -----------------------------------------------------------

    [Fact]
    public void A_contributor_can_leave()
    {
        var h = NewGroup();
        var person = Join(h, 1);

        var result = h.Leave(person, deleteIfLast: false, T0.AddMinutes(9));

        Assert.Equal(LeaveOutcome.Left, result.Value);
        Assert.False(h.Members.Single(m => m.ProfileId == person).IsActive);
    }

    [Fact]
    public void When_the_admin_leaves_the_longest_standing_member_becomes_admin()
    {
        var h = NewGroup();
        var later = Join(h, 20);
        var earliest = Join(h, 5);

        var result = h.Leave(Owner, deleteIfLast: false, T0.AddMinutes(30));

        Assert.Equal(LeaveOutcome.Left, result.Value);
        Assert.Equal(HouseholdRole.Admin, h.Members.Single(m => m.ProfileId == earliest).Role);
        Assert.Equal(HouseholdRole.Contributor, h.Members.Single(m => m.ProfileId == later).Role);
        Assert.Single(h.Members, m => m.IsActive && m.Role == HouseholdRole.Admin);
    }

    [Fact]
    public void The_last_member_must_confirm_before_the_household_is_deleted()
    {
        var h = NewGroup();

        var result = h.Leave(Owner, deleteIfLast: false, T0.AddMinutes(1));

        Assert.Equal("household.last-member-needs-confirm", result.Error?.Code);
        Assert.True(h.Members.Single().IsActive);
    }

    [Fact]
    public void The_last_member_can_delete_the_household_by_confirming()
    {
        var h = NewGroup();

        var result = h.Leave(Owner, deleteIfLast: true, T0.AddMinutes(1));

        Assert.Equal(LeaveOutcome.HouseholdDeleted, result.Value);
    }

    [Fact]
    public void A_personal_household_cannot_be_left()
    {
        var h = NewPersonal();

        Assert.Equal("household.personal-protected", h.Leave(Owner, deleteIfLast: true, T0.AddMinutes(1)).Error?.Code);
    }

    [Fact]
    public void A_non_member_cannot_leave()
    {
        var h = NewGroup();

        Assert.Equal("household.not-a-member", h.Leave(Guid.CreateVersion7(), false, T0.AddMinutes(1)).Error?.Code);
    }

    // ---- invites -----------------------------------------------------------

    [Fact]
    public void The_admin_can_create_an_invite_that_lasts_seven_days()
    {
        var h = NewGroup();

        var invite = h.CreateInvite(Owner, "hash-1", T0).Value;

        Assert.Equal(T0.AddDays(7), invite.ExpiresAt);
        Assert.Equal(Owner, invite.CreatedBy);
    }

    [Fact]
    public void A_contributor_can_invite_only_when_the_toggle_is_on()
    {
        var h = NewGroup();
        var person = Join(h, 1);

        Assert.Equal("household.invite-not-allowed", h.CreateInvite(person, "h", T0).Error?.Code);

        h.UpdateSettings(Owner, Settings() with { Permissions = Permissions.Defaults with { ContributorsCanInvite = true } });

        Assert.True(h.CreateInvite(person, "h", T0).IsSuccess);
    }

    [Fact]
    public void Nobody_can_invite_into_a_personal_household()
    {
        var h = NewPersonal();

        Assert.Equal("household.personal-protected", h.CreateInvite(Owner, "h", T0).Error?.Code);
    }

    [Fact]
    public void A_non_member_cannot_create_an_invite()
    {
        var h = NewGroup();

        Assert.Equal("household.not-a-member", h.CreateInvite(Guid.CreateVersion7(), "h", T0).Error?.Code);
    }

    [Fact]
    public void Accepting_an_invite_joins_as_a_contributor_and_uses_it_up()
    {
        var h = NewGroup();
        h.CreateInvite(Owner, "hash-1", T0);
        var newcomer = Guid.CreateVersion7();

        var result = h.AcceptInvite("hash-1", newcomer, T0.AddDays(1));

        Assert.True(result.IsSuccess);
        Assert.Equal(HouseholdRole.Contributor, h.Members.Single(m => m.ProfileId == newcomer).Role);
        Assert.Equal("invite.invalid-or-expired", h.AcceptInvite("hash-1", Guid.CreateVersion7(), T0.AddDays(1)).Error?.Code);
    }

    [Fact]
    public void An_expired_invite_is_refused()
    {
        var h = NewGroup();
        h.CreateInvite(Owner, "hash-1", T0);

        var result = h.AcceptInvite("hash-1", Guid.CreateVersion7(), T0.AddDays(7));

        Assert.Equal("invite.invalid-or-expired", result.Error?.Code);
    }

    [Fact]
    public void A_revoked_invite_is_refused()
    {
        var h = NewGroup();
        var invite = h.CreateInvite(Owner, "hash-1", T0).Value;
        h.RevokeInvite(Owner, invite.Id, T0.AddHours(1));

        Assert.Equal("invite.invalid-or-expired", h.AcceptInvite("hash-1", Guid.CreateVersion7(), T0.AddHours(2)).Error?.Code);
    }

    [Fact]
    public void An_unknown_token_is_refused()
    {
        var h = NewGroup();

        Assert.Equal("invite.invalid-or-expired", h.AcceptInvite("nope", Guid.CreateVersion7(), T0).Error?.Code);
    }

    [Fact]
    public void An_existing_member_accepting_an_invite_is_a_conflict_and_does_not_burn_it()
    {
        var h = NewGroup();
        h.CreateInvite(Owner, "hash-1", T0);

        var result = h.AcceptInvite("hash-1", Owner, T0.AddHours(1));

        Assert.Equal("household.already-member", result.Error?.Code);
        Assert.True(h.AcceptInvite("hash-1", Guid.CreateVersion7(), T0.AddHours(2)).IsSuccess);
    }

    [Fact]
    public void The_admin_can_revoke_any_invite_and_the_inviter_their_own()
    {
        var h = NewGroup();
        h.UpdateSettings(Owner, Settings() with { Permissions = Permissions.Defaults with { ContributorsCanInvite = true } });
        var a = Join(h, 1);
        var b = Join(h, 2);
        var byA = h.CreateInvite(a, "ha", T0).Value;
        var byB = h.CreateInvite(b, "hb", T0).Value;

        Assert.True(h.RevokeInvite(a, byA.Id, T0).IsSuccess);
        Assert.Equal("household.invite-not-allowed", h.RevokeInvite(a, byB.Id, T0).Error?.Code);
        Assert.True(h.RevokeInvite(Owner, byB.Id, T0).IsSuccess);
    }

    [Fact]
    public void Revoking_an_unknown_or_already_revoked_invite_is_not_found()
    {
        var h = NewGroup();
        var invite = h.CreateInvite(Owner, "h", T0).Value;
        h.RevokeInvite(Owner, invite.Id, T0);

        Assert.Equal("invite.not-found", h.RevokeInvite(Owner, invite.Id, T0).Error?.Code);
        Assert.Equal("invite.not-found", h.RevokeInvite(Owner, Guid.CreateVersion7(), T0).Error?.Code);
    }

    [Fact]
    public void Pending_invites_hide_used_revoked_and_expired_ones_and_contributors_see_only_their_own()
    {
        var h = NewGroup();
        h.UpdateSettings(Owner, Settings() with { Permissions = Permissions.Defaults with { ContributorsCanInvite = true } });
        var a = Join(h, 1);
        h.CreateInvite(Owner, "live-admin", T0);
        h.CreateInvite(a, "live-a", T0);
        var revoked = h.CreateInvite(Owner, "revoked", T0).Value;
        h.RevokeInvite(Owner, revoked.Id, T0);
        h.CreateInvite(Owner, "used", T0);
        h.AcceptInvite("used", Guid.CreateVersion7(), T0.AddHours(1));
        var now = T0.AddDays(1);

        Assert.Equal(2, h.PendingInvitesFor(Owner, now).Value.Count);
        Assert.Single(h.PendingInvitesFor(a, now).Value);
        Assert.Empty(h.PendingInvitesFor(Owner, T0.AddDays(8)).Value);
        Assert.Equal("household.not-a-member", h.PendingInvitesFor(Guid.CreateVersion7(), now).Error?.Code);
    }
}
