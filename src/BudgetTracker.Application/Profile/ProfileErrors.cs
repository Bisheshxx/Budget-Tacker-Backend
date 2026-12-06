using BudgetTracker.Domain.SharedKernel;

namespace BudgetTracker.Application.Profile;

public static class ProfileErrors
{
    public static Error NotFound { get; } = Error.NotFound("profile.not-found", "No profile exists yet.");
}
