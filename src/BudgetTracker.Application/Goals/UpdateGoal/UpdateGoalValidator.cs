using FluentValidation;

namespace BudgetTracker.Application.Goals.UpdateGoal;

internal sealed class UpdateGoalValidator : AbstractValidator<UpdateGoalCommand>
{
    public UpdateGoalValidator() => this.AddTermRules();
}
