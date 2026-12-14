using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Recurring.GetConfirmedHistory;

/// <summary>Whether the template ever posted; drives the delete dialog's wording.</summary>
public sealed record GetConfirmedHistoryQuery(Guid RecurringId) : IQuery<Result<ConfirmedHistoryResponse>>;
