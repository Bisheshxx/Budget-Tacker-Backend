using BudgetTracker.Domain.Categories;
using BudgetTracker.Domain.Goals;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.Profiles;
using BudgetTracker.Domain.Recurring;
using BudgetTracker.Domain.Transactions;
using Microsoft.EntityFrameworkCore;

namespace BudgetTracker.Infrastructure.Persistence;

internal sealed class HouseholdRepository(AppDbContext db) : IHouseholdRepository
{
    private IQueryable<Household> Full => db.Set<Household>().Include(h => h.Members).Include(h => h.Invites).AsSplitQuery();

    public Task<Household?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        Full.FirstOrDefaultAsync(h => h.Id == id, cancellationToken);

    public Task<Household?> GetPersonalAsync(Guid ownerId, CancellationToken cancellationToken) =>
        Full.FirstOrDefaultAsync(h => h.PersonalOwnerId == ownerId, cancellationToken);

    public Task<Household?> GetByInviteIdAsync(Guid inviteId, CancellationToken cancellationToken) =>
        Full.FirstOrDefaultAsync(h => h.Invites.Any(i => i.Id == inviteId), cancellationToken);

    public Task<Household?> GetByInviteTokenHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        Full.FirstOrDefaultAsync(h => h.Invites.Any(i => i.TokenHash == tokenHash), cancellationToken);

    public void Add(Household household) => db.Set<Household>().Add(household);

    public void Remove(Household household) => db.Set<Household>().Remove(household);
}

internal sealed class UserProfileRepository(AppDbContext db) : IUserProfileRepository
{
    public Task<UserProfile?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<UserProfile>().FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public void Add(UserProfile profile) => db.Set<UserProfile>().Add(profile);
}

internal sealed class CategoryRepository(AppDbContext db) : ICategoryRepository
{
    public Task<Category?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<Category>().FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public Task<bool> NameExistsAsync(Guid householdId, string name, Guid? exceptId, CancellationToken cancellationToken) =>
        db.Set<Category>().AnyAsync(c => c.HouseholdId == householdId && c.Name == name && c.Id != exceptId, cancellationToken);

    public Task<bool> IsUsedByRecurringAsync(Guid categoryId, CancellationToken cancellationToken) =>
        db.Set<RecurringTransaction>().AnyAsync(r => r.CategoryId == categoryId, cancellationToken);

    public void Add(Category category) => db.Set<Category>().Add(category);

    public void Remove(Category category) => db.Set<Category>().Remove(category);
}

internal sealed class TransactionRepository(AppDbContext db) : ITransactionRepository
{
    public Task<Transaction?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<Transaction>().FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

    public void Add(Transaction transaction) => db.Set<Transaction>().Add(transaction);

    public void Remove(Transaction transaction) => db.Set<Transaction>().Remove(transaction);
}

internal sealed class RecurringTransactionRepository(AppDbContext db) : IRecurringTransactionRepository
{
    public Task<RecurringTransaction?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<RecurringTransaction>().FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public void Add(RecurringTransaction template) => db.Set<RecurringTransaction>().Add(template);

    public async Task RemoveAsync(RecurringTransaction template, CancellationToken cancellationToken)
    {
        // Posted entries survive the template: sever the link first (runs inside the command's transaction).
        await db.Set<Transaction>()
            .Where(t => t.RecurringTransactionId == template.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RecurringTransactionId, (Guid?)null), cancellationToken);
        db.Set<RecurringTransaction>().Remove(template);
    }
}

internal sealed class RecurringOccurrenceRepository(AppDbContext db) : IRecurringOccurrenceRepository
{
    public Task<RecurringOccurrence?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<RecurringOccurrence>().FirstOrDefaultAsync(o => o.Id == id, cancellationToken);

    public Task<RecurringOccurrence?> FindAsync(Guid recurringTransactionId, DateOnly date, CancellationToken cancellationToken) =>
        db.Set<RecurringOccurrence>().FirstOrDefaultAsync(o => o.RecurringTransactionId == recurringTransactionId && o.OccurrenceDate == date, cancellationToken);

    public Task<RecurringOccurrence?> FindByTransactionAsync(Guid transactionId, CancellationToken cancellationToken) =>
        db.Set<RecurringOccurrence>().FirstOrDefaultAsync(o => o.TransactionId == transactionId, cancellationToken);

    public void Add(RecurringOccurrence occurrence) => db.Set<RecurringOccurrence>().Add(occurrence);
}

internal sealed class GoalRepository(AppDbContext db) : IGoalRepository
{
    public Task<Goal?> GetOwnedAsync(Guid id, Guid userId, CancellationToken cancellationToken) =>
        db.Set<Goal>().FirstOrDefaultAsync(g => g.Id == id && g.UserId == userId, cancellationToken);

    public async Task<IReadOnlyList<Goal>> ListOwnedAsync(IReadOnlyCollection<Guid> ids, Guid userId, CancellationToken cancellationToken) =>
        await db.Set<Goal>().Where(g => ids.Contains(g.Id) && g.UserId == userId).ToListAsync(cancellationToken);

    public Task<bool> ExistsAsync(Guid userId, GoalCadence cadence, DateOnly windowStart, CancellationToken cancellationToken) =>
        db.Set<Goal>().AnyAsync(g => g.UserId == userId && g.Cadence == cadence && g.WindowStart == windowStart, cancellationToken);

    public void Add(Goal goal) => db.Set<Goal>().Add(goal);

    public void Remove(Goal goal) => db.Set<Goal>().Remove(goal);
}
