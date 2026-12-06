using BudgetTracker.Application.Transactions;
using FluentValidation;

namespace BudgetTracker.Application.Recurring.CreateRecurring;

internal sealed class CreateRecurringValidator : AbstractValidator<CreateRecurringCommand>
{
    public CreateRecurringValidator() => this.AddFieldRules();
}
