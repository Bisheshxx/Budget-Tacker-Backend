using BudgetTracker.Application.Transactions;
using FluentValidation;

namespace BudgetTracker.Application.Recurring.UpdateRecurring;

internal sealed class UpdateRecurringValidator : AbstractValidator<UpdateRecurringCommand>
{
    public UpdateRecurringValidator() => this.AddFieldRules();
}
