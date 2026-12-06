using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Abstractions.Authorization;
using BudgetTracker.Domain.Categories;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.SharedKernel;
using BudgetTracker.Domain.Transactions;
using Mediator;

namespace BudgetTracker.Application.Transactions.CreateTransaction;

internal sealed class CreateTransactionHandler(
    ITransactionRepository transactions,
    ICategoryRepository categories,
    IHouseholdAccess access,
    ICurrentUser user,
    TimeProvider clock) : ICommandHandler<CreateTransactionCommand, Result<TransactionResponse>>
{
    public async ValueTask<Result<TransactionResponse>> Handle(CreateTransactionCommand command, CancellationToken cancellationToken)
    {
        if (await access.FindAsync(command.HouseholdId, cancellationToken) is null)
        {
            return HouseholdErrors.NotAMember;
        }

        if (!await TransactionValidation.CategoryUsableAsync(categories, command.CategoryId, command.HouseholdId, cancellationToken))
        {
            return TransactionErrors.CategoryUnavailable;
        }

        var recorded = Transaction.Record(
            Guid.CreateVersion7(),
            command.HouseholdId,
            user.Id,
            command.CategoryId,
            command.Type,
            command.AmountCents,
            command.Note,
            command.TransactionDate,
            clock.GetUtcNow());
        if (recorded.IsFailure)
        {
            return recorded.Error;
        }

        transactions.Add(recorded.Value);
        return TransactionResponse.From(recorded.Value, recurringOwnerId: null);
    }
}
