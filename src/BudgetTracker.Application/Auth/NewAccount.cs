using BudgetTracker.Application.Auth.Register;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.Profiles;
using BudgetTracker.Domain.SharedKernel;

namespace BudgetTracker.Application.Auth;

/// <summary>Everything a fresh account owns besides its login: the profile and the Personal household (Admin).</summary>
internal static class NewAccount
{
    public static Result Open(
        IUserProfileRepository profiles,
        IHouseholdRepository households,
        Guid userId,
        string email,
        string? timeZone,
        DateTimeOffset now)
    {
        var zone = timeZone is { } tz && TimeZoneInfo.TryFindSystemTimeZoneById(tz, out _) ? tz : "UTC";
        var personal = Household.CreatePersonal(
            Guid.CreateVersion7(),
            userId,
            new HouseholdSettings(RegisterHandler.PersonalName, RegisterHandler.DefaultCurrency, 1, zone, Permissions.Defaults),
            now);
        if (personal.IsFailure)
        {
            return Result.Failure(personal.Error);
        }

        profiles.Add(UserProfile.Register(userId, email, now));
        households.Add(personal.Value);
        return Result.Success();
    }
}
