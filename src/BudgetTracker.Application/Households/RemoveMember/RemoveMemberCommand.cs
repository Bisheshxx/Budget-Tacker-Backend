using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Households.RemoveMember;

/// <summary>Admin only. <c>PersonId</c> is the member being removed (not the actor), from the route.</summary>
public sealed record RemoveMemberCommand(Guid HouseholdId, Guid PersonId) : ICommand<Result>;
