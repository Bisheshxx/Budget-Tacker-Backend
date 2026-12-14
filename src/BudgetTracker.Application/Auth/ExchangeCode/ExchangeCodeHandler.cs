using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Auth.ExchangeCode;

internal sealed class ExchangeCodeHandler(IExchangeCodeStore codes, IIdentityService identity, ITokenService tokens)
    : ICommandHandler<ExchangeCodeCommand, Result<AuthTokensResponse>>
{
    public async ValueTask<Result<AuthTokensResponse>> Handle(ExchangeCodeCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.Code) || codes.Redeem(command.Code) is not { } userId)
        {
            return AuthErrors.ExchangeCodeInvalid;
        }

        var user = await identity.FindAsync(userId, cancellationToken);
        return user is null ? AuthErrors.ExchangeCodeInvalid : await tokens.IssueAsync(user, cancellationToken);
    }
}
