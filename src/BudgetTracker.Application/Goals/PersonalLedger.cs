namespace BudgetTracker.Application.Goals;

/// <summary>What Goals measure: the caller's Personal household, its currency and Period day, and "today" in its zone.</summary>
internal sealed record PersonalLedger(Guid HouseholdId, string Currency, int PeriodStartDay, DateOnly Today);
