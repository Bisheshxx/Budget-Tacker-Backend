using BudgetTracker.Domain.SharedKernel;

namespace BudgetTracker.Domain.Transactions;

public static class TransactionErrors
{
    public static Error NotFound { get; } =
        Error.NotFound("transaction.not-found", "That transaction does not exist.");

    public static Error EditNotAllowed { get; } =
        Error.Forbidden("transaction.edit-not-allowed", "You are not allowed to edit this entry.");

    public static Error DeleteNotAllowed { get; } =
        Error.Forbidden("transaction.delete-not-allowed", "You are not allowed to delete this entry.");

    public static Error StaleVersion { get; } =
        Error.Conflict("transaction.stale-version", "Someone else changed this entry. Reload it and try again.");

    public static Error CategoryUnavailable { get; } =
        Error.Validation("transaction.category-unavailable", "That category can't be used in this group.");

    public static Error AmountNotPositive { get; } =
        Error.Validation(
            "validation.failed",
            "The amount must be more than zero.",
            new Dictionary<string, string[]> { ["amountCents"] = ["The amount must be more than zero."] });
}
