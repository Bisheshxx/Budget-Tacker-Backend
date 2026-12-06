using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Auth.ResendConfirmation;

internal sealed class ResendConfirmationHandler(IIdentityService identity) : ICommandHandler<ResendConfirmationCommand, Result>
{
    public async ValueTask<Result> Handle(ResendConfirmationCommand command, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(command.Email))
        {
            var account = await identity.FindUnconfirmedAsync(command.Email.Trim(), cancellationToken);
            if (account is { } id)
            {
                await identity.SendConfirmationAsync(id, cancellationToken);
            }
        }

        return Result.Success();
    }
}
