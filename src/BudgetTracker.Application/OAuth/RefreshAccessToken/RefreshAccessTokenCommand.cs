using BudgetTracker.Application.Abstractions.Behaviors;
using BudgetTracker.Application.Auth;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.OAuth.RefreshAccessToken;

/// <summary>
/// <c>grant_type=refresh_token</c> for an OAuth client: the same rotation and reuse detection as the app's own
/// refresh, limited to that client's tokens. Not one transaction: revoking a family on reuse must persist.
/// </summary>
public sealed record RefreshAccessTokenCommand(string? ClientId, string? ClientSecret, string? RefreshToken)
    : ICommand<Result<AuthTokensResponse>>, INoTransaction;
