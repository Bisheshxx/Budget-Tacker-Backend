using BudgetTracker.Application.Abstractions.Behaviors;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Auth.Logout;

/// <summary>Always succeeds, even for an unknown token, so it is safe to retry.</summary>
public sealed record LogoutCommand(string RefreshToken) : ICommand<Result>, INoTransaction;
