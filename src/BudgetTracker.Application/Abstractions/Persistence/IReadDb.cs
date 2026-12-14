using BudgetTracker.Domain.Categories;
using BudgetTracker.Domain.Goals;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.Profiles;
using BudgetTracker.Domain.Recurring;
using BudgetTracker.Domain.Transactions;

namespace BudgetTracker.Application.Abstractions.Persistence;

/// <summary>
/// The query side: no-tracking sets that queries project straight into response DTOs. Never used to load an
/// aggregate for a change. There are no global tenancy filters, so every query scopes by household explicitly.
/// </summary>
public interface IReadDb
{
    IQueryable<Household> Households { get; }

    IQueryable<HouseholdMember> HouseholdMembers { get; }

    IQueryable<HouseholdInvite> HouseholdInvites { get; }

    IQueryable<UserProfile> Profiles { get; }

    IQueryable<Category> Categories { get; }

    IQueryable<Transaction> Transactions { get; }

    IQueryable<RecurringTransaction> RecurringTransactions { get; }

    IQueryable<RecurringOccurrence> RecurringOccurrences { get; }

    /// <summary>User-scoped, not household-scoped: always filter by the caller's id.</summary>
    IQueryable<Goal> Goals { get; }
}
