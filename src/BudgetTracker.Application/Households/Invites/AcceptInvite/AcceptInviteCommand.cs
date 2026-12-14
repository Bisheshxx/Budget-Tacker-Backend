using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Households.Invites.AcceptInvite;

public sealed record AcceptInviteCommand(string Token) : ICommand<Result<AcceptedInviteResponse>>;
