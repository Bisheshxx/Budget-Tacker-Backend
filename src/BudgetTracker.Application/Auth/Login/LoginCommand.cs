using BudgetTracker.Application.Abstractions.Behaviors;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Auth.Login;

/// <summary>Not one transaction: a failed attempt must still count towards lockout.</summary>
public sealed record LoginCommand(string Email, string Password) : ICommand<Result<AuthTokensResponse>>, INoTransaction;
