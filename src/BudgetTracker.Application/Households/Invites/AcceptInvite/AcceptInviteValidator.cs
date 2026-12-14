using FluentValidation;

namespace BudgetTracker.Application.Households.Invites.AcceptInvite;

internal sealed class AcceptInviteValidator : AbstractValidator<AcceptInviteCommand>
{
    public AcceptInviteValidator() => RuleFor(x => x.Token).NotEmpty().MaximumLength(200);
}
