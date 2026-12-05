using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Households.UpdateHouseholdSettings;

/// <summary>Admin only. <c>HouseholdId</c> comes from the route.</summary>
public sealed record UpdateHouseholdSettingsCommand(
    Guid HouseholdId,
    string Name,
    string Currency,
    int PeriodStartDay,
    string TimeZone,
    PermissionsResponse Permissions) : ICommand<Result<HouseholdResponse>>;
