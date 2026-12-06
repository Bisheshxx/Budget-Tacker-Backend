using BudgetTracker.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace BudgetTracker.Infrastructure.Idempotency;

/// <summary>A create request seen under an <c>Idempotency-Key</c>: in progress until its response is stored.</summary>
public sealed class IdempotencyRecord
{
    public Guid UserId { get; set; }

    public string Key { get; set; } = string.Empty;

    public string RequestHash { get; set; } = string.Empty;

    public int? StatusCode { get; set; }

    public string? ResponseBody { get; set; }

    public string? ResponseLocation { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

internal sealed class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    public void Configure(EntityTypeBuilder<IdempotencyRecord> builder)
    {
        builder.ToTable("idempotency_keys");
        builder.HasKey(r => new { r.UserId, r.Key });
        builder.Property(r => r.Key).HasMaxLength(64);
        builder.Property(r => r.RequestHash).HasMaxLength(64).IsRequired();
        builder.HasIndex(r => r.CreatedAt);
    }
}

public enum IdempotencyClaim
{
    /// <summary>First time this key is seen: run the request.</summary>
    Started,

    /// <summary>Same key, same request, finished: replay the stored response.</summary>
    Completed,

    /// <summary>Same key, same request, still running.</summary>
    InProgress,

    /// <summary>Same key, different request.</summary>
    KeyReused,
}

/// <summary>
/// Stores create responses per (user, key) for 24 hours. Uses its own scope (and so its own connection), so it is
/// never part of the command's transaction: a claim is visible to a concurrent retry at once.
/// </summary>
public sealed class IdempotencyStore(IServiceScopeFactory scopes, TimeProvider clock)
{
    public static readonly TimeSpan Retention = TimeSpan.FromHours(24);

    public async Task<(IdempotencyClaim Claim, IdempotencyRecord? Stored)> ClaimAsync(
        Guid userId, string key, string requestHash, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = clock.GetUtcNow();

        // Expired keys are free again.
        await db.IdempotencyRecords
            .Where(r => r.UserId == userId && r.Key == key && r.CreatedAt < now - Retention)
            .ExecuteDeleteAsync(cancellationToken);

        db.IdempotencyRecords.Add(new IdempotencyRecord { UserId = userId, Key = key, RequestHash = requestHash, CreatedAt = now });
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return (IdempotencyClaim.Started, null);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            db.ChangeTracker.Clear();
        }

        var existing = await db.IdempotencyRecords.AsNoTracking()
            .FirstAsync(r => r.UserId == userId && r.Key == key, cancellationToken);
        if (existing.RequestHash != requestHash)
        {
            return (IdempotencyClaim.KeyReused, null);
        }

        return existing.StatusCode is null ? (IdempotencyClaim.InProgress, null) : (IdempotencyClaim.Completed, existing);
    }

    public async Task CompleteAsync(Guid userId, string key, int statusCode, string? body, string? location, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.IdempotencyRecords
            .Where(r => r.UserId == userId && r.Key == key)
            .ExecuteUpdateAsync(
                s => s.SetProperty(r => r.StatusCode, statusCode)
                    .SetProperty(r => r.ResponseBody, body)
                    .SetProperty(r => r.ResponseLocation, location),
                cancellationToken);
    }

    /// <summary>The request failed unexpectedly: free the key so the client can retry.</summary>
    public async Task ReleaseAsync(Guid userId, string key, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.IdempotencyRecords.Where(r => r.UserId == userId && r.Key == key).ExecuteDeleteAsync(cancellationToken);
    }
}
