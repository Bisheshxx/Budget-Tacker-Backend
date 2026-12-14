using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Households.ListHouseholds;

/// <summary>Every household the caller is an active member of, with their role.</summary>
public sealed record ListHouseholdsQuery : IQuery<Result<IReadOnlyList<HouseholdResponse>>>;
