using BudgetTracker.Application.Abstractions.Persistence;
using BudgetTracker.Domain.Categories;
using BudgetTracker.Domain.Goals;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.Profiles;
using BudgetTracker.Domain.Recurring;
using BudgetTracker.Domain.SharedKernel;
using BudgetTracker.Domain.Transactions;
using BudgetTracker.Infrastructure.Identity;
using BudgetTracker.Infrastructure.Idempotency;
using BudgetTracker.Infrastructure.OAuth;
using BudgetTracker.Infrastructure.Realtime;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace BudgetTracker.Infrastructure.Persistence;

/// <summary>
/// The single EF Core context: Identity tables, the aggregates, refresh tokens, idempotency records and the
/// data-protection key ring. It is the unit of work for commands and the no-tracking read side for queries.
/// </summary>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options, ChangeCollector changes)
    : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>(options), IUnitOfWork, IReadDb, IDataProtectionKeyContext
{
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

    public DbSet<OAuthClient> OAuthClients => Set<OAuthClient>();

    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    // ---- IReadDb: no tracking, ever -----------------------------------------

    IQueryable<Household> IReadDb.Households => Set<Household>().AsNoTracking();

    IQueryable<HouseholdMember> IReadDb.HouseholdMembers => Set<HouseholdMember>().AsNoTracking();

    IQueryable<HouseholdInvite> IReadDb.HouseholdInvites => Set<HouseholdInvite>().AsNoTracking();

    IQueryable<UserProfile> IReadDb.Profiles => Set<UserProfile>().AsNoTracking();

    IQueryable<Category> IReadDb.Categories => Set<Category>().AsNoTracking();

    IQueryable<Transaction> IReadDb.Transactions => Set<Transaction>().AsNoTracking();

    IQueryable<RecurringTransaction> IReadDb.RecurringTransactions => Set<RecurringTransaction>().AsNoTracking();

    IQueryable<RecurringOccurrence> IReadDb.RecurringOccurrences => Set<RecurringOccurrence>().AsNoTracking();

    IQueryable<Goal> IReadDb.Goals => Set<Goal>().AsNoTracking();

    // ---- IUnitOfWork ---------------------------------------------------------

    async Task<IUnitOfWorkTransaction> IUnitOfWork.BeginTransactionAsync(CancellationToken cancellationToken) =>
        new UnitOfWorkTransaction(await Database.BeginTransactionAsync(cancellationToken), changes);

    async Task IUnitOfWork.SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrencyConflictException(ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg)
        {
            throw new UniqueConstraintViolationException(pg.ConstraintName ?? string.Empty, ex);
        }
    }

    IReadOnlyList<IDomainEvent> IUnitOfWork.TakeDomainEvents()
    {
        var aggregates = ChangeTracker.Entries<IAggregateRoot>().Select(e => e.Entity).ToList();
        var events = aggregates.SelectMany(a => a.DomainEvents).ToList();
        aggregates.ForEach(a => a.ClearDomainEvents());
        return events;
    }

    void IUnitOfWork.DiscardChanges()
    {
        ChangeTracker.Clear();
        changes.Discard();
    }

    /// <summary>Records which households changed (the realtime hint), published once the data is committed.</summary>
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        await changes.CollectAsync(this, cancellationToken);
        var saved = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        if (Database.CurrentTransaction is null)
        {
            changes.Flush();
        }

        return saved;
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }

    private sealed class UnitOfWorkTransaction(IDbContextTransaction inner, ChangeCollector changes) : IUnitOfWorkTransaction
    {
        public async Task CommitAsync(CancellationToken cancellationToken)
        {
            await inner.CommitAsync(cancellationToken);
            changes.Flush();
        }

        public async Task RollbackAsync(CancellationToken cancellationToken)
        {
            await inner.RollbackAsync(cancellationToken);
            changes.Discard();
        }

        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }
}
