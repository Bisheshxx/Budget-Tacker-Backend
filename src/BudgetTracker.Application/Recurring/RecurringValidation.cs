using BudgetTracker.Application.Transactions;
using BudgetTracker.Domain.Categories;
using BudgetTracker.Domain.Recurring;
using FluentValidation;

namespace BudgetTracker.Application.Recurring;

internal static class RecurringValidation
{
    private static readonly int[] ValidNth = [1, 2, 3, 4, -1];

    public static void AddFieldRules<T>(this AbstractValidator<T> validator)
        where T : IRecurringFields
    {
        validator.RuleFor(x => x.CategoryId).NotEmpty().WithMessage("Choose a category.");
        validator.RuleFor(x => x.Name).Must(n => !string.IsNullOrWhiteSpace(n)).WithMessage("Enter a name.")
            .MaximumLength(RecurringTransaction.MaxNameLength);
        validator.RuleFor(x => x.AmountCents).GreaterThan(0).WithMessage("The amount must be more than zero.");
        validator.RuleFor(x => x.Kind).IsInEnum();
        validator.RuleFor(x => x.Frequency).IsInEnum();
        validator.RuleFor(x => x.FirstDueDate).NotEqual(default(DateOnly)).WithMessage("Choose the first due date.")
            .When(x => x.MonthlyRule is not NthWeekdayRule);
        validator.RuleFor(x => ((DayOfMonthRule)x.MonthlyRule!).Day).InclusiveBetween(1, 28)
            .OverridePropertyName("monthlyRule.day")
            .When(x => x.MonthlyRule is DayOfMonthRule);
        validator.RuleFor(x => ((NthWeekdayRule)x.MonthlyRule!).Weekday).InclusiveBetween(0, 6)
            .OverridePropertyName("monthlyRule.weekday")
            .When(x => x.MonthlyRule is NthWeekdayRule);
        validator.RuleFor(x => ((NthWeekdayRule)x.MonthlyRule!).Nth).Must(n => ValidNth.Contains(n))
            .WithMessage("Use 1, 2, 3, 4, or -1 for the last one.")
            .OverridePropertyName("monthlyRule.nth")
            .When(x => x.MonthlyRule is NthWeekdayRule);
    }

    public static TemplateFields ToFields(this IRecurringFields f) =>
        new(f.CategoryId, f.Name, f.AmountCents, f.Kind, f.Frequency, f.MonthlyRule?.ToDomain(), f.FirstDueDate);

    public static async Task<bool> CategoryUsableAsync(ICategoryRepository categories, Guid categoryId, Guid householdId, CancellationToken cancellationToken) =>
        (await categories.GetAsync(categoryId, cancellationToken))?.IsAvailableTo(householdId) == true;
}
