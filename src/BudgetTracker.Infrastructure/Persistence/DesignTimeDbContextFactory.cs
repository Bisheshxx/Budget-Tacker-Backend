using BudgetTracker.Application.Abstractions;
using BudgetTracker.Infrastructure.Realtime;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace BudgetTracker.Infrastructure.Persistence;

/// <summary>
/// Used only by <c>dotnet ef</c> to build the model for migrations. Never connects unless you run
/// <c>dotnet ef database update</c>, which reads the connection from <c>BUDGET_DB</c> or the local Docker default.
/// </summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("BUDGET_DB")
            ?? "Host=localhost;Port=5433;Database=budgettracker;Username=budgettracker;Password=budgettracker-dev-only";
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connection)
            .UseSnakeCaseNamingConvention()
            .Options;
        return new AppDbContext(options, new ChangeCollector(new NoFeed()));
    }

    private sealed class NoFeed : IHouseholdChangeFeed
    {
        public void Publish(HouseholdChanged change)
        {
        }

        public HouseholdSubscription Subscribe(Guid householdId) =>
            new(System.Threading.Channels.Channel.CreateUnbounded<HouseholdChanged>().Reader, () => { });
    }
}
