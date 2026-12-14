using BudgetTracker.Application.Abstractions.Behaviors;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Auth.Refresh;

/// <summary>Not one transaction: revoking a family on reuse must persist even though the call fails.</summary>
public sealed record RefreshCommand(string RefreshToken) : ICommand<Result<AuthTokensResponse>>, INoTransaction;
