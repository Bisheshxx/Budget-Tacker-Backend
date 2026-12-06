using BudgetTracker.Application.Households;
using FluentValidation;

namespace BudgetTracker.Application.Profile.UpdateProfile;

internal sealed class UpdateProfileValidator : AbstractValidator<UpdateProfileCommand>
{
    public UpdateProfileValidator()
    {
        RuleFor(x => x.DisplayName).MaximumLength(80);
        RuleFor(x => x.Currency).CurrencyCode();
        RuleFor(x => x.BudgetPeriodStartDay).InclusiveBetween(1, 28);
        RuleFor(x => x.MonthlyBudgetTargetCents).GreaterThanOrEqualTo(0);
    }
}
