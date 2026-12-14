using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Households.ListPeople;

/// <summary>Current and former members, one row per person (their latest membership), so entries keep an author.</summary>
public sealed record ListPeopleQuery(Guid HouseholdId) : IQuery<Result<IReadOnlyList<HouseholdMemberResponse>>>;
