using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Recurring.ListRecurring;

/// <summary>All templates (active first) or only active ones, oldest-created first.</summary>
public sealed record ListRecurringQuery(Guid HouseholdId, bool? Active) : IQuery<Result<IReadOnlyList<RecurringTransactionResponse>>>;
