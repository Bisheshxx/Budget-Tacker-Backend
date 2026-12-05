using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Households.CreateHousehold;

/// <summary>Create a group with the caller as Admin. Returns the new household.</summary>
public sealed record CreateHouseholdCommand(string Name, string Currency, int PeriodStartDay, string TimeZone)
    : ICommand<Result<HouseholdResponse>>;
