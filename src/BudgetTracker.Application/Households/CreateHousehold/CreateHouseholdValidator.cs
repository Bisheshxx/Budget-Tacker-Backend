using FluentValidation;

namespace BudgetTracker.Application.Households.CreateHousehold;

internal sealed class CreateHouseholdValidator : AbstractValidator<CreateHouseholdCommand>
{
    public CreateHouseholdValidator()
    {
        RuleFor(x => x.Name).HouseholdName();
        RuleFor(x => x.Currency).CurrencyCode();
    }
}
