using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Auth.Logout;

internal sealed class LogoutHandler(ITokenService tokens) : ICommandHandler<LogoutCommand, Result>
{
    public async ValueTask<Result> Handle(LogoutCommand command, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(command.RefreshToken))
        {
            await tokens.RevokeFamilyAsync(command.RefreshToken, cancellationToken);
        }

        return Result.Success();
    }
}
