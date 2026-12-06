using BudgetTracker.Domain.Recurring;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Recurring.CreateRecurring;

/// <summary>Any member. For nth-weekday rules the server derives the first due date. Reconciles inline after commit.</summary>
public sealed record CreateRecurringCommand(
    Guid HouseholdId,
    Guid CategoryId,
    string Name,
    int AmountCents,
    RecurringKind Kind,
    RecurringFrequency Frequency,
    MonthlyRuleDto? MonthlyRule,
    DateOnly FirstDueDate) : ICommand<Result<RecurringTransactionResponse>>, IRecurringFields;
