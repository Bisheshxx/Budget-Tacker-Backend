using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Households.Invites.CreateInvite;

/// <summary>Admin, or anyone when the invite toggle is on. The token is returned once; only its hash is stored.</summary>
public sealed record CreateInviteCommand(Guid HouseholdId) : ICommand<Result<CreatedInviteResponse>>;
