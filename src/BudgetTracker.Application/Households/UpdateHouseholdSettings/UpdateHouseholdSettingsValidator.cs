using FluentValidation;

namespace BudgetTracker.Application.Households.UpdateHouseholdSettings;

internal sealed class UpdateHouseholdSettingsValidator : AbstractValidator<UpdateHouseholdSettingsCommand>
{
    public UpdateHouseholdSettingsValidator()
    {
        RuleFor(x => x.Name).HouseholdName();
        RuleFor(x => x.Currency).CurrencyCode();
        RuleFor(x => x.Permissions).NotNull();
    }
}
