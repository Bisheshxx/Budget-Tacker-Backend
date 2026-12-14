using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Auth.Login;

internal sealed class LoginHandler(IIdentityService identity, ITokenService tokens)
    : ICommandHandler<LoginCommand, Result<AuthTokensResponse>>
{
    public async ValueTask<Result<AuthTokensResponse>> Handle(LoginCommand command, CancellationToken cancellationToken)
    {
        var user = await identity.CheckPasswordAsync(command.Email.Trim(), command.Password, cancellationToken);
        return user.IsFailure ? user.Error : await tokens.IssueAsync(user.Value, cancellationToken);
    }
}
