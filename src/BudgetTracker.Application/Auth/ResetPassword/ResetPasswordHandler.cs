using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Auth.ResetPassword;

internal sealed class ResetPasswordHandler(IIdentityService identity, ITokenService tokens)
    : ICommandHandler<ResetPasswordCommand, Result>
{
    public async ValueTask<Result> Handle(ResetPasswordCommand command, CancellationToken cancellationToken)
    {
        var reset = await identity.ResetPasswordAsync(command.AccountId, command.Token, command.NewPassword, cancellationToken);
        if (reset.IsFailure)
        {
            return reset;
        }

        await tokens.RevokeAllAsync(command.AccountId, cancellationToken);
        return Result.Success();
    }
}
