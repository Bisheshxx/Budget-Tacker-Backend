using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Households;
using BudgetTracker.Application.Households.CreateHousehold;
using BudgetTracker.Application.Households.LeaveHousehold;
using BudgetTracker.Application.Households.RemoveMember;
using BudgetTracker.Application.Households.TransferAdmin;
using BudgetTracker.Application.Households.UpdateHouseholdSettings;
using BudgetTracker.Domain.Households;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace BudgetTracker.UnitTests.Application.Households;

public class HouseholdHandlerTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private readonly FakeRepo _repo = new();
    private readonly FakeUser _user = new(Guid.CreateVersion7());
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 29, 8, 0, 0, TimeSpan.Zero));

    private sealed class FakeUser(Guid id) : ICurrentUser
    {
        public Guid Id { get; set; } = id;
    }

    private sealed class FakeRepo : IHouseholdRepository
    {
        public Dictionary<Guid, Household> Store { get; } = [];

        public Task<Household?> GetAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(Store.GetValueOrDefault(id));

        public Task<Household?> GetPersonalAsync(Guid ownerId, CancellationToken cancellationToken) =>
            Task.FromResult(Store.Values.FirstOrDefault(h => h.PersonalOwnerId == ownerId));

        public Task<Household?> GetByInviteIdAsync(Guid inviteId, CancellationToken cancellationToken) =>
            Task.FromResult(Store.Values.FirstOrDefault(h => h.Invites.Any(i => i.Id == inviteId)));

        public Task<Household?> GetByInviteTokenHashAsync(string tokenHash, CancellationToken cancellationToken) =>
            Task.FromResult(Store.Values.FirstOrDefault(h => h.Invites.Any(i => i.TokenHash == tokenHash)));

        public void Add(Household household) => Store[household.Id] = household;

        public void Remove(Household household) => Store.Remove(household.Id);
    }

    private static PermissionsResponse AllOff => new(false, false, false, false);

    private async Task<HouseholdResponse> CreateAsync()
    {
        var handler = new CreateHouseholdHandler(_repo, _user, _clock);
        var result = await handler.Handle(new CreateHouseholdCommand(" Home ", "NZD", 1, "Pacific/Auckland"), Ct);
        return result.Value;
    }

    [Fact]
    public async Task Create_makes_the_caller_admin_with_default_permissions()
    {
        var created = await CreateAsync();

        Assert.Equal("Home", created.Name);
        Assert.Equal("admin", created.Role);
        Assert.False(created.IsPersonal);
        Assert.True(created.Permissions.ContributorsCanEditOthers);
        Assert.False(created.Permissions.ContributorsCanInvite);
        Assert.Contains(created.Id, _repo.Store.Keys);
    }

    [Fact]
    public async Task Create_reports_a_bad_time_zone_as_a_domain_error_and_stores_nothing()
    {
        var handler = new CreateHouseholdHandler(_repo, _user, _clock);

        var result = await handler.Handle(new CreateHouseholdCommand("Home", "NZD", 1, "Mars/Olympus"), Ct);

        Assert.Equal("household.time-zone-unknown", result.Error?.Code);
        Assert.Empty(_repo.Store);
    }

    [Fact]
    public async Task Settings_update_is_admin_only_and_returns_the_callers_view()
    {
        var created = await CreateAsync();
        var handler = new UpdateHouseholdSettingsHandler(_repo, _user);
        var command = new UpdateHouseholdSettingsCommand(created.Id, "Flat", "AUD", 5, "Australia/Sydney", AllOff);

        var ok = await handler.Handle(command, Ct);

        Assert.Equal("Flat", ok.Value.Name);
        Assert.Equal(5, ok.Value.PeriodStartDay);
        Assert.False(ok.Value.Permissions.ContributorsCanEditOthers);

        _user.Id = Guid.CreateVersion7();
        var stranger = await handler.Handle(command, Ct);
        Assert.Equal("household.not-a-member", stranger.Error?.Code);
    }

    [Fact]
    public async Task An_unknown_household_looks_like_not_a_member()
    {
        var missing = Guid.CreateVersion7();

        Assert.Equal("household.not-a-member",
            (await new RemoveMemberHandler(_repo, _user, _clock).Handle(new RemoveMemberCommand(missing, Guid.CreateVersion7()), Ct)).Error?.Code);
        Assert.Equal("household.not-a-member",
            (await new TransferAdminHandler(_repo, _user).Handle(new TransferAdminCommand(missing, Guid.CreateVersion7()), Ct)).Error?.Code);
        Assert.Equal("household.not-a-member",
            (await new LeaveHouseholdHandler(_repo, _user, _clock).Handle(new LeaveHouseholdCommand(missing, false), Ct)).Error?.Code);
    }

    [Fact]
    public async Task Remove_and_transfer_act_as_the_token_user()
    {
        var created = await CreateAsync();
        var admin = _user.Id;
        var household = _repo.Store[created.Id];
        var a = Guid.CreateVersion7();
        var b = Guid.CreateVersion7();
        household.AddMember(a, _clock.GetUtcNow());
        household.AddMember(b, _clock.GetUtcNow());

        // A contributor cannot remove anyone.
        _user.Id = a;
        var denied = await new RemoveMemberHandler(_repo, _user, _clock).Handle(new RemoveMemberCommand(created.Id, b), Ct);
        Assert.Equal("household.admin-only", denied.Error?.Code);

        // The admin can, and can then hand the role over.
        _user.Id = admin;
        Assert.True((await new RemoveMemberHandler(_repo, _user, _clock).Handle(new RemoveMemberCommand(created.Id, b), Ct)).IsSuccess);
        Assert.True((await new TransferAdminHandler(_repo, _user).Handle(new TransferAdminCommand(created.Id, a), Ct)).IsSuccess);
        Assert.Equal(HouseholdRole.Admin, household.ActiveMember(a)!.Role);
    }

    [Fact]
    public async Task Last_member_leaving_deletes_the_household_only_when_confirmed()
    {
        var created = await CreateAsync();
        var handler = new LeaveHouseholdHandler(_repo, _user, _clock);

        var unconfirmed = await handler.Handle(new LeaveHouseholdCommand(created.Id, false), Ct);
        Assert.Equal("household.last-member-needs-confirm", unconfirmed.Error?.Code);
        Assert.Contains(created.Id, _repo.Store.Keys);

        var confirmed = await handler.Handle(new LeaveHouseholdCommand(created.Id, true), Ct);
        Assert.True(confirmed.IsSuccess);
        Assert.DoesNotContain(created.Id, _repo.Store.Keys);
    }

    [Theory]
    [InlineData("", "NZD", false)]
    [InlineData("Home", "nzd", false)]
    [InlineData("Home", "NZDD", false)]
    [InlineData("Home", "NZD", true)]
    public void Create_validator_checks_name_and_currency_shape(string name, string currency, bool valid)
    {
        var result = new CreateHouseholdValidator().Validate(new CreateHouseholdCommand(name, currency, 1, "Pacific/Auckland"));

        Assert.Equal(valid, result.IsValid);
    }

    [Fact]
    public void Name_is_limited_to_80_characters()
    {
        var result = new CreateHouseholdValidator().Validate(new CreateHouseholdCommand(new string('x', 81), "NZD", 1, "Pacific/Auckland"));

        Assert.False(result.IsValid);
    }
}
