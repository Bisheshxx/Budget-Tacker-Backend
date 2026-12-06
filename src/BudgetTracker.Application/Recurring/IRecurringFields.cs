using BudgetTracker.Domain.Recurring;

namespace BudgetTracker.Application.Recurring;

/// <summary>The editable fields, shared by create and update.</summary>
public interface IRecurringFields
{
    Guid CategoryId { get; }

    string Name { get; }

    int AmountCents { get; }

    RecurringKind Kind { get; }

    RecurringFrequency Frequency { get; }

    MonthlyRuleDto? MonthlyRule { get; }

    DateOnly FirstDueDate { get; }
}
