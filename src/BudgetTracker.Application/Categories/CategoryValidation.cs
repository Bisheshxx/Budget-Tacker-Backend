using FluentValidation;

namespace BudgetTracker.Application.Categories;

internal static class CategoryValidation
{
    public static void AddFieldRules<T>(this AbstractValidator<T> validator)
        where T : ICategoryFields
    {
        validator.RuleFor(x => x.Name).Must(n => !string.IsNullOrWhiteSpace(n)).WithMessage("Enter a name.")
            .MaximumLength(50);
        validator.RuleFor(x => x.ColorHex).NotEmpty().Matches("^#[0-9A-Fa-f]{6}$").WithMessage("Use a colour such as #3b82f6.");
        validator.RuleFor(x => x.Icon).MaximumLength(50);
    }
}
