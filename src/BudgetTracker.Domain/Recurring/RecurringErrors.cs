using BudgetTracker.Domain.SharedKernel;

namespace BudgetTracker.Domain.Recurring;

public static class RecurringErrors
{
    public static Error NotFound { get; } =
        Error.NotFound("recurring.not-found", "That recurring transaction does not exist.");

    public static Error EditNotAllowed { get; } =
        Error.Forbidden("recurring.edit-not-allowed", "You are not allowed to change this recurring transaction.");

    public static Error DeleteNotAllowed { get; } =
        Error.Forbidden("recurring.delete-not-allowed", "You are not allowed to delete this recurring transaction.");

    public static Error CategoryUnavailable { get; } =
        Error.Validation("recurring.category-unavailable", "That category can't be used in this group.");

    public static Error RuleMismatch { get; } =
        Error.Validation("recurring.rule-mismatch", "A monthly rule is required for monthly repeats, and only for those.");

    public static Error OccurrenceNotFound { get; } =
        Error.NotFound("occurrence.not-found", "That occurrence does not exist.");

    public static Error NotADueDate { get; } =
        Error.Validation("occurrence.not-a-due-date", "That date is not on this recurring transaction's schedule.");

    public static Error AlreadyConfirmed { get; } =
        Error.Conflict("occurrence.already-confirmed", "That occurrence was already posted. Undo it instead.");

    public static Error Invalid(string field, string message) =>
        Error.Validation("validation.failed", message, new Dictionary<string, string[]> { [field] = [message] });
}
