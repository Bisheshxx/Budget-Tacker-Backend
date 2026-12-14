using FluentValidation;

namespace BudgetTracker.Application.Goals.CreateGoal;

internal sealed class CreateGoalValidator : AbstractValidator<CreateGoalCommand>
{
    public CreateGoalValidator()
    {
        RuleFor(x => x.Cadence).IsInEnum();
        this.AddTermRules();
    }
}
