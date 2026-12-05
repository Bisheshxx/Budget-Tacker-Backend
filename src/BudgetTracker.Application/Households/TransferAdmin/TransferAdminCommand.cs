using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Households.TransferAdmin;

/// <summary>Admin only; the caller becomes a Contributor. <c>PersonId</c> is the new Admin.</summary>
public sealed record TransferAdminCommand(Guid HouseholdId, Guid PersonId) : ICommand<Result>;
