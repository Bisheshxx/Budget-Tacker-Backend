using BudgetTracker.Domain.Categories;
using BudgetTracker.Domain.Transactions;
using FluentValidation;

namespace BudgetTracker.Application.Transactions;

internal static class TransactionValidation
{
    public static void AddFieldRules<T>(this AbstractValidator<T> validator)
        where T : ITransactionFields
    {
        validator.RuleFor(x => x.Type).IsInEnum();
        validator.RuleFor(x => x.AmountCents).GreaterThan(0).WithMessage("The amount must be more than zero.");
        validator.RuleFor(x => x.Note).MaximumLength(Transaction.MaxNoteLength);
        validator.RuleFor(x => x.TransactionDate).NotEqual(default(DateOnly)).WithMessage("Choose a date.");
    }

    /// <summary>A category may be null (Uncategorized), a system one, or this household's own.</summary>
    public static async Task<bool> CategoryUsableAsync(ICategoryRepository categories, Guid? categoryId, Guid householdId, CancellationToken cancellationToken)
    {
        if (categoryId is null)
        {
            return true;
        }

        var category = await categories.GetAsync(categoryId.Value, cancellationToken);
        return category?.IsAvailableTo(householdId) == true;
    }
}
