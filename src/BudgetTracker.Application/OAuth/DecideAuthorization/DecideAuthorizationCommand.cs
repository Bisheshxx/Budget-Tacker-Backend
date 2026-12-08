using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.OAuth.DecideAuthorization;

/// <summary>
/// The signed-in user approves or denies a client on the consent page. The request is validated again (the page
/// only relays it), and the answer is always a URL the API built: a code on approval, <c>access_denied</c> otherwise.
/// </summary>
public sealed record DecideAuthorizationCommand(AuthorizationRequest Request, bool Approve) : ICommand<Result<AuthorizationRedirect>>;
