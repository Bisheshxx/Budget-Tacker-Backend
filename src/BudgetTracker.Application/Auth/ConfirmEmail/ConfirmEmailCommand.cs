using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Auth.ConfirmEmail;

/// <summary>From the emailed link: <c>AccountId</c> is whose email is being confirmed (not the actor; there is none yet).</summary>
public sealed record ConfirmEmailCommand(Guid AccountId, string Token) : ICommand<Result<AuthTokensResponse>>;
