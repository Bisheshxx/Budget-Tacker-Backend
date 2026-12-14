using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Auth.ResetPassword;

/// <summary>From the emailed link. A successful reset signs out every session (all refresh tokens revoked).</summary>
public sealed record ResetPasswordCommand(Guid AccountId, string Token, string NewPassword) : ICommand<Result>;
