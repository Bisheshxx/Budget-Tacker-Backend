using FluentValidation;

namespace BudgetTracker.Application.Auth;

internal static class AccountValidation
{
    public static IRuleBuilderOptions<T, string> AccountEmail<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().WithMessage("Enter your email address.").WithErrorCode(InvalidEmail)
            .MaximumLength(254).WithMessage("That email address is too long.").WithErrorCode(InvalidEmail)
            .EmailAddress().WithMessage("Enter a valid email address.").WithErrorCode(InvalidEmail);

    private const string InvalidEmail = "auth.invalid-email";
}
