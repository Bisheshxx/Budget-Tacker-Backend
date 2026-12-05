using BudgetTracker.Domain.Households;
using Xunit;

namespace BudgetTracker.UnitTests.Domain.Households;

/// <summary>The permission matrix: role x toggles x authorship (docs/endpoints.md section 1).</summary>
public class HouseholdPolicyTests
{
    private static readonly Guid Me = Guid.CreateVersion7();
    private static readonly Guid Other = Guid.CreateVersion7();

    private static Permissions Only(bool edit = false, bool delete = false, bool categories = false, bool invite = false) =>
        new(edit, delete, categories, invite);

    // ---- entries (transactions) -------------------------------------------

    [Theory]
    // role,        edit,  author,        expected
    [InlineData(HouseholdRole.Admin, false, "other", true)]
    [InlineData(HouseholdRole.Admin, false, "none", true)]
    [InlineData(HouseholdRole.Contributor, false, "me", true)]
    [InlineData(HouseholdRole.Contributor, false, "other", false)]
    [InlineData(HouseholdRole.Contributor, true, "other", true)]
    [InlineData(HouseholdRole.Contributor, false, "none", false)] // auto-posted: no author (Q8)
    [InlineData(HouseholdRole.Contributor, true, "none", true)]
    public void Editing_an_entry(HouseholdRole role, bool editToggle, string author, bool expected)
    {
        var result = HouseholdPolicy.CanEditEntry(role, Only(edit: editToggle), Me, AuthorOf(author));

        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData(HouseholdRole.Admin, false, "other", true)]
    [InlineData(HouseholdRole.Admin, false, "none", true)]
    [InlineData(HouseholdRole.Contributor, false, "me", true)]
    [InlineData(HouseholdRole.Contributor, false, "other", false)]
    [InlineData(HouseholdRole.Contributor, true, "other", true)]
    [InlineData(HouseholdRole.Contributor, false, "none", false)] // by default a Contributor cannot undo a posted entry
    [InlineData(HouseholdRole.Contributor, true, "none", true)]
    public void Deleting_an_entry(HouseholdRole role, bool deleteToggle, string author, bool expected)
    {
        var result = HouseholdPolicy.CanDeleteEntry(role, Only(delete: deleteToggle), Me, AuthorOf(author));

        Assert.Equal(expected, result);
    }

    [Fact]
    public void The_edit_and_delete_toggles_are_independent()
    {
        Assert.False(HouseholdPolicy.CanDeleteEntry(HouseholdRole.Contributor, Only(edit: true), Me, Other));
        Assert.False(HouseholdPolicy.CanEditEntry(HouseholdRole.Contributor, Only(delete: true), Me, Other));
    }

    // ---- categories and invites -------------------------------------------

    [Theory]
    [InlineData(HouseholdRole.Admin, false, true)]
    [InlineData(HouseholdRole.Contributor, false, false)]
    [InlineData(HouseholdRole.Contributor, true, true)]
    public void Managing_categories(HouseholdRole role, bool toggle, bool expected) =>
        Assert.Equal(expected, HouseholdPolicy.CanManageCategories(role, Only(categories: toggle)));

    [Theory]
    [InlineData(HouseholdRole.Admin, false, true)]
    [InlineData(HouseholdRole.Contributor, false, false)]
    [InlineData(HouseholdRole.Contributor, true, true)]
    public void Inviting(HouseholdRole role, bool toggle, bool expected) =>
        Assert.Equal(expected, HouseholdPolicy.CanInvite(role, Only(invite: toggle)));

    // ---- recurring templates (handoff 10.6: creator, Admin, or the toggle) ---

    [Theory]
    [InlineData(HouseholdRole.Admin, false, "other", true)]
    [InlineData(HouseholdRole.Contributor, false, "me", true)]
    [InlineData(HouseholdRole.Contributor, false, "other", false)]
    [InlineData(HouseholdRole.Contributor, true, "other", true)]
    public void Changing_a_recurring_template(HouseholdRole role, bool editToggle, string creator, bool expected) =>
        Assert.Equal(expected, HouseholdPolicy.CanChangeTemplate(role, Only(edit: editToggle), Me, AuthorOf(creator)));

    [Theory]
    [InlineData(HouseholdRole.Admin, false, "other", true)]
    [InlineData(HouseholdRole.Contributor, false, "me", true)]
    [InlineData(HouseholdRole.Contributor, false, "other", false)]
    [InlineData(HouseholdRole.Contributor, true, "other", true)]
    public void Deleting_a_recurring_template_uses_the_delete_toggle(HouseholdRole role, bool deleteToggle, string creator, bool expected) =>
        Assert.Equal(expected, HouseholdPolicy.CanDeleteTemplate(role, Only(delete: deleteToggle), Me, AuthorOf(creator)));

    [Fact]
    public void Deleting_a_template_ignores_the_edit_toggle()
    {
        Assert.False(HouseholdPolicy.CanDeleteTemplate(HouseholdRole.Contributor, Only(edit: true), Me, Other));
    }

    private static Guid? AuthorOf(string who) => who switch
    {
        "me" => Me,
        "other" => Other,
        _ => null,
    };
}
