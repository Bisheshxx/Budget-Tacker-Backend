using FluentValidation;

namespace BudgetTracker.Application.Households.Invites.PreviewInvite;

internal sealed class PreviewInviteValidator : AbstractValidator<PreviewInviteQuery>
{
    public PreviewInviteValidator() => RuleFor(x => x.Token).NotEmpty().MaximumLength(200);
}
