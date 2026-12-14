using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Recurring.ListOccurrencesInRange;

/// <summary>Resolved occurrences of the given templates in <c>[start, end)</c>. Templates the caller can't see are omitted.</summary>
public sealed record ListOccurrencesInRangeQuery(IReadOnlyList<Guid> Ids, DateOnly Start, DateOnly End)
    : IQuery<Result<IReadOnlyList<RecurringOccurrenceResponse>>>;
