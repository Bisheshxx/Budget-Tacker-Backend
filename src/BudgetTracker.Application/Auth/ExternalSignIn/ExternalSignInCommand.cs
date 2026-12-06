using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Auth.ExternalSignIn;

/// <summary>
/// Sent by the Google callback once Google has vouched for the user. Signs in, links or creates the account (a new
/// one gets its profile and Personal household in the same transaction) and returns a one-time exchange code.
/// <c>TimeZone</c> is the browser's IANA zone passed to <c>/google/start</c>, used only for a new Personal household.
/// </summary>
public sealed record ExternalSignInCommand(ExternalLogin Login, string? TimeZone) : ICommand<Result<string>>;
