using FluentValidation;

namespace BudgetTracker.Application.Goals.MarkGoalsCelebrated;

internal sealed class MarkGoalsCelebratedValidator : AbstractValidator<MarkGoalsCelebratedCommand>
{
    public MarkGoalsCelebratedValidator() => RuleFor(x => x.GoalIds).NotEmpty().WithMessage("List at least one goal.");
}
