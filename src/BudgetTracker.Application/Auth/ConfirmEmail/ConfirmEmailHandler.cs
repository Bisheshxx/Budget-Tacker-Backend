using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Auth.ConfirmEmail;

internal sealed class ConfirmEmailHandler(IIdentityService identity, ITokenService tokens)
    : ICommandHandler<ConfirmEmailCommand, Result<AuthTokensResponse>>
{
    public async ValueTask<Result<AuthTokensResponse>> Handle(ConfirmEmailCommand command, CancellationToken cancellationToken)
    {
        var confirmed = await identity.ConfirmEmailAsync(command.AccountId, command.Token, cancellationToken);
        return confirmed.IsFailure ? confirmed.Error : await tokens.IssueAsync(confirmed.Value, cancellationToken);
    }
}
