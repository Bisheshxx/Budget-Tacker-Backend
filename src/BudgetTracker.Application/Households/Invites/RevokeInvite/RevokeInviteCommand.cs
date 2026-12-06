using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Households.Invites.RevokeInvite;

/// <summary>The Admin may revoke any invite; anyone else only their own. Invisible invites are a 404.</summary>
public sealed record RevokeInviteCommand(Guid InviteId) : ICommand<Result>;
