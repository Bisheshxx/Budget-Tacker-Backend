using FluentValidation;

namespace BudgetTracker.Application.Auth.Register;

internal sealed class RegisterValidator : AbstractValidator<RegisterCommand>
{
    public RegisterValidator()
    {
        RuleFor(x => x.Email).AccountEmail();
        RuleFor(x => x.Password).NotEmpty().MaximumLength(256);
    }
}
