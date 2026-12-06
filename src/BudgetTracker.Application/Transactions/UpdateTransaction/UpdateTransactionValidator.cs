using FluentValidation;

namespace BudgetTracker.Application.Transactions.UpdateTransaction;

internal sealed class UpdateTransactionValidator : AbstractValidator<UpdateTransactionCommand>
{
    public UpdateTransactionValidator()
    {
        this.AddFieldRules();
        RuleFor(x => x.Version).GreaterThan(0);
    }
}
