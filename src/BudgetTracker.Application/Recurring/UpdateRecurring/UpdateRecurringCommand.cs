using BudgetTracker.Domain.Recurring;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Recurring.UpdateRecurring;

/// <summary>Creator, Admin, or the edit toggle. Only future occurrences change. Reconciles inline after commit.</summary>
public sealed record UpdateRecurringCommand(
    Guid RecurringId,
    Guid CategoryId,
    string Name,
    int AmountCents,
    RecurringKind Kind,
    RecurringFrequency Frequency,
    MonthlyRuleDto? MonthlyRule,
    DateOnly FirstDueDate) : ICommand<Result<RecurringTransactionResponse>>, IRecurringFields;
