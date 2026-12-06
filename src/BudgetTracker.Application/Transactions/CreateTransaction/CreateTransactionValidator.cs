using FluentValidation;

namespace BudgetTracker.Application.Transactions.CreateTransaction;

internal sealed class CreateTransactionValidator : AbstractValidator<CreateTransactionCommand>
{
    public CreateTransactionValidator() => this.AddFieldRules();
}
