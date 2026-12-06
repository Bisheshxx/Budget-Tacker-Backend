using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Recurring.UndoOccurrence;

/// <summary>
/// Deletes the posted transaction and flips the occurrence to skipped, in one transaction, so it never re-posts.
/// Needs the delete right on that transaction (auto-posted rows have no author: Admin or the toggle). Idempotent.
/// </summary>
public sealed record UndoOccurrenceCommand(Guid OccurrenceId) : ICommand<Result<RecurringOccurrenceResponse>>;
