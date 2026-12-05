using FluentValidation;

namespace BudgetTracker.Application.Households;

internal static class HouseholdSettingsValidation
{
    public static IRuleBuilderOptions<T, string> HouseholdName<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().MaximumLength(80);

    /// <summary>ISO 4217 shape: three uppercase letters.</summary>
    public static IRuleBuilderOptions<T, string> CurrencyCode<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().Matches("^[A-Z]{3}$").WithMessage("Use a 3-letter currency code such as NZD.");
}
