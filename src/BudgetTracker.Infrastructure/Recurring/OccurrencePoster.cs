using BudgetTracker.Application.Recurring;
using BudgetTracker.Domain.Transactions;
using BudgetTracker.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace BudgetTracker.Infrastructure.Recurring;

/// <summary>
/// The two idempotent recurring writes (docs/backend-handoff.md §10.3), each occurrence in its own transaction:
/// <list type="number">
/// <item>insert the transaction, <c>ON CONFLICT (recurring_transaction_id, transaction_date) DO NOTHING</c>, else read the winner's id;</item>
/// <item>insert the confirmed occurrence, <c>ON CONFLICT (recurring_transaction_id, occurrence_date) DO NOTHING</c>.</item>
/// </list>
/// If the occurrence already exists for a different transaction (it was skipped or undone meanwhile), roll back so
/// nothing posts. Raw SQL because EF Core has no upsert; this is the only raw SQL in the application.
/// </summary>
internal sealed class OccurrencePoster(AppDbContext db, TimeProvider clock) : IOccurrencePoster
{
    // Mapped by the snake_case convention: columns status, transaction_id.
    private sealed record ExistingOccurrence(string Status, Guid? TransactionId);

    public async Task<PostOutcome> PostAsync(OccurrencePost post, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var type = post.Type == TransactionType.Income ? "income" : "expense";
        var candidateId = Guid.CreateVersion7();

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var inserted = await db.Database.SqlQuery<Guid>(
            $"""
            INSERT INTO transactions
                (id, household_id, category_id, type, amount_cents, note, transaction_date, created_at, created_by, updated_by, updated_at, version, recurring_transaction_id)
            VALUES
                ({candidateId}, {post.HouseholdId}, {post.CategoryId}, {type}, {post.AmountCents}, {post.Note}, {post.Date}, {now}, NULL, NULL, NULL, 1, {post.TemplateId})
            ON CONFLICT (recurring_transaction_id, transaction_date) DO NOTHING
            RETURNING id AS "Value"
            """).ToListAsync(cancellationToken);

        var wroteTransaction = inserted.Count == 1;
        var transactionId = wroteTransaction
            ? inserted[0]
            : await db.Database.SqlQuery<Guid>(
                $"""
                SELECT id AS "Value" FROM transactions
                WHERE recurring_transaction_id = {post.TemplateId} AND transaction_date = {post.Date}
                """).SingleAsync(cancellationToken);

        var occurrence = await db.Database.SqlQuery<Guid>(
            $"""
            INSERT INTO recurring_transaction_occurrences
                (id, recurring_transaction_id, occurrence_date, status, transaction_id, created_at)
            VALUES
                ({Guid.CreateVersion7()}, {post.TemplateId}, {post.Date}, 'confirmed', {transactionId}, {now})
            ON CONFLICT (recurring_transaction_id, occurrence_date) DO NOTHING
            RETURNING id AS "Value"
            """).ToListAsync(cancellationToken);

        if (occurrence.Count == 0)
        {
            var existing = await db.Database.SqlQuery<ExistingOccurrence>(
                $"""
                SELECT status, transaction_id FROM recurring_transaction_occurrences
                WHERE recurring_transaction_id = {post.TemplateId} AND occurrence_date = {post.Date}
                """).SingleAsync(cancellationToken);

            if (existing.TransactionId != transactionId)
            {
                // Skipped or undone while we ran: it must not post.
                await transaction.RollbackAsync(cancellationToken);
                return PostOutcome.ResolvedElsewhere;
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return wroteTransaction ? PostOutcome.Posted : PostOutcome.AlreadyPosted;
    }

    public async Task<IReadOnlyList<Guid>> HouseholdsWithActiveTemplatesAsync(CancellationToken cancellationToken) =>
        await db.Set<Domain.Recurring.RecurringTransaction>()
            .AsNoTracking()
            .Where(r => r.Active)
            .Select(r => r.HouseholdId)
            .Distinct()
            .ToListAsync(cancellationToken);
}
