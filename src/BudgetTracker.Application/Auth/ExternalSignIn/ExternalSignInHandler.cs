using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.Profiles;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Auth.ExternalSignIn;

internal sealed class ExternalSignInHandler(
    IIdentityService identity,
    IUserProfileRepository profiles,
    IHouseholdRepository households,
    IExchangeCodeStore codes,
    TimeProvider clock) : ICommandHandler<ExternalSignInCommand, Result<string>>
{
    public async ValueTask<Result<string>> Handle(ExternalSignInCommand command, CancellationToken cancellationToken)
    {
        var account = await identity.SignInExternalAsync(command.Login, cancellationToken);
        if (account.IsFailure)
        {
            return account.Error;
        }

        if (account.Value.Created)
        {
            var opened = NewAccount.Open(profiles, households, account.Value.UserId, account.Value.Email, command.TimeZone, clock.GetUtcNow());
            if (opened.IsFailure)
            {
                return opened.Error;
            }
        }

        // If the commit later fails, the code points at no account and the exchange rejects it.
        return codes.Issue(account.Value.UserId);
    }
}
