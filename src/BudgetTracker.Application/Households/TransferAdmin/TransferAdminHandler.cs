using BudgetTracker.Application.Abstractions;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Households.TransferAdmin;

internal sealed class TransferAdminHandler(IHouseholdRepository households, ICurrentUser user)
    : ICommandHandler<TransferAdminCommand, Result>
{
    public async ValueTask<Result> Handle(TransferAdminCommand command, CancellationToken cancellationToken)
    {
        var household = await households.GetAsync(command.HouseholdId, cancellationToken);
        return household is null
            ? Result.Failure(HouseholdErrors.NotAMember)
            : household.TransferAdmin(user.Id, command.PersonId);
    }
}
