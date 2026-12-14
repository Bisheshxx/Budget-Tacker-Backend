using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.OAuth.GetAuthorization;

/// <summary>
/// Validates an authorization request without deciding it: <c>GET /oauth/authorize</c> uses it before sending the
/// browser to the consent page, and the consent page uses it to show who is asking.
/// </summary>
public sealed record GetAuthorizationQuery(AuthorizationRequest Request) : IQuery<Result<AuthorizationDetails>>;
