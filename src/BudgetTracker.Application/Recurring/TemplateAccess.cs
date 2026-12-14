using BudgetTracker.Application.Abstractions.Authorization;
using BudgetTracker.Domain.Recurring;

namespace BudgetTracker.Application.Recurring;

internal static class TemplateAccess
{
    /// <summary>The template and the caller's membership in its household; invisible templates are a 404.</summary>
    public static async Task<(RecurringTransaction? Template, Membership? Membership)> FindAsync(
        IRecurringTransactionRepository templates,
        IHouseholdAccess access,
        Guid id,
        CancellationToken cancellationToken)
    {
        var template = await templates.GetAsync(id, cancellationToken);
        var membership = template is null ? null : await access.FindAsync(template.HouseholdId, cancellationToken);
        return membership is null ? (null, null) : (template, membership);
    }
}
