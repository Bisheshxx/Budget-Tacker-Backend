using FluentValidation;

namespace BudgetTracker.Application.Auth.ExternalSignIn;

internal sealed class ExternalSignInValidator : AbstractValidator<ExternalSignInCommand>
{
    public ExternalSignInValidator()
    {
        RuleFor(x => x.Login.Provider).NotEmpty();
        RuleFor(x => x.Login.ProviderKey).NotEmpty();
    }
}
