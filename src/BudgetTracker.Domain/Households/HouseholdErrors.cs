using BudgetTracker.Domain.SharedKernel;

namespace BudgetTracker.Domain.Households;

/// <summary>Household error codes (registry: docs/endpoints.md section 11). <c>Detail</c> is shown to users unchanged.</summary>
public static class HouseholdErrors
{
    public static Error NotAMember { get; } =
        Error.Forbidden("household.not-a-member", "You are not a member of this group.");

    public static Error AdminOnly { get; } =
        Error.Forbidden("household.admin-only", "Only the group's Admin can do that.");

    public static Error InviteNotAllowed { get; } =
        Error.Forbidden("household.invite-not-allowed", "You are not allowed to manage invites for this group.");

    public static Error TimeZoneUnknown { get; } =
        Error.Validation("household.time-zone-unknown", "That time zone is not recognised.");

    public static Error TimeZoneRequired { get; } =
        Error.Validation("household.time-zone-required", "A group needs a time zone.");

    public static Error PersonalProtected { get; } =
        Error.Validation("household.personal-protected", "Your personal space can't be left, deleted or shared.");

    public static Error UseLeave { get; } =
        Error.Validation("household.use-leave", "To remove yourself, leave the group instead.");

    public static Error PersonNotMember { get; } =
        Error.Validation("household.person-not-member", "That person is not an active member of this group.");

    public static Error AlreadyMember { get; } =
        Error.Conflict("household.already-member", "You are already a member of this group.");

    public static Error LastMemberNeedsConfirm { get; } =
        Error.Conflict("household.last-member-needs-confirm", "You are the last member. Leaving will delete the group and everything in it.");

    public static Error InviteInvalidOrExpired { get; } =
        Error.Validation("invite.invalid-or-expired", "This invite link is invalid or has expired.");

    public static Error InviteNotFound { get; } =
        Error.NotFound("invite.not-found", "That invite does not exist.");

    public static Error Invalid(string field, string message) =>
        Error.Validation("validation.failed", message, new Dictionary<string, string[]> { [field] = [message] });
}
