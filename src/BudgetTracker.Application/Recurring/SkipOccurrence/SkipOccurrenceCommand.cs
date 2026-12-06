using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Recurring.SkipOccurrence;

/// <summary>Records an upcoming occurrence as skipped so it never posts. Idempotent; a posted one needs undo instead.</summary>
public sealed record SkipOccurrenceCommand(Guid RecurringId, DateOnly OccurrenceDate) : ICommand<Result<RecurringOccurrenceResponse>>;
