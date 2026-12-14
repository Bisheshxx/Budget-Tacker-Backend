using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Auth.ForgotPassword;

internal sealed class ForgotPasswordHandler(IIdentityService identity) : ICommandHandler<ForgotPasswordCommand, Result>
{
    public async ValueTask<Result> Handle(ForgotPasswordCommand command, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(command.Email))
        {
            await identity.SendPasswordResetAsync(command.Email.Trim(), cancellationToken);
        }

        return Result.Success();
    }
}
