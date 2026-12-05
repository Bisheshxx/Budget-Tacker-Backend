using Microsoft.EntityFrameworkCore;

namespace BudgetTracker.Infrastructure.Persistence;

/// <summary>
/// The single EF Core context. Phase 0 has no entities; Identity and the household aggregates arrive in phase 1.
/// </summary>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options);
