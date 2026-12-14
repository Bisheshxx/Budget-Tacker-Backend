using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Auth.Refresh;

internal sealed class RefreshHandler(ITokenService tokens) : ICommandHandler<RefreshCommand, Result<AuthTokensResponse>>
{
    public async ValueTask<Result<AuthTokensResponse>> Handle(RefreshCommand command, CancellationToken cancellationToken) =>
        await tokens.RefreshAsync(command.RefreshToken, cancellationToken);
}
