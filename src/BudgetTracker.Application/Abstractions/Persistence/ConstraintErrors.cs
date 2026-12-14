using BudgetTracker.Application.Auth;
using BudgetTracker.Domain.Categories;
using BudgetTracker.Domain.Goals;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.Recurring;
using BudgetTracker.Domain.SharedKernel;

namespace BudgetTracker.Application.Abstractions.Persistence;

/// <summary>
/// Names of the unique indexes that carry invariants (Infrastructure creates them with these names), and the
/// error each one means when a concurrent write wins the race.
/// </summary>
public static class ConstraintErrors
{
    public const string CategoryName = "categories_household_name_key";
    public const string ActiveMembership = "household_members_one_active_membership";
    public const string OccurrencePerDate = "recurring_occurrences_template_date_key";
    public const string TransactionPerOccurrence = "transactions_recurring_date_key";
    public const string UserName = "UserNameIndex";
    public const string GoalPerWindow = "goals_user_cadence_window_key";

    public static Error? For(string constraintName) => constraintName switch
    {
        CategoryName => CategoryErrors.NameTaken,
        ActiveMembership => HouseholdErrors.AlreadyMember,
        OccurrencePerDate => RecurringErrors.AlreadyConfirmed,
        UserName => AuthErrors.EmailTaken,
        GoalPerWindow => GoalErrors.AlreadyExists,
        _ => null,
    };
}
