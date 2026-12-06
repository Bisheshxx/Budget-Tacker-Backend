using BudgetTracker.Infrastructure.Persistence;
using BudgetTracker.Infrastructure.Realtime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

[assembly: AssemblyFixture(typeof(BudgetTracker.IntegrationTests.Infrastructure.TestHost))]

namespace BudgetTracker.IntegrationTests.Infrastructure;

/// <summary>One Postgres container (migrated once) and one API host for the whole test run.</summary>
public sealed class TestHost : IAsyncLifetime
{
    private readonly PostgreSqlContainer _db = new PostgreSqlBuilder("postgres:17").Build();

    public ApiFactory Factory { get; private set; } = null!;

    public string ConnectionString => _db.GetConnectionString();

    public async ValueTask InitializeAsync()
    {
        await _db.StartAsync();
        await MigrateAsync(_db.GetConnectionString());
        Factory = new ApiFactory(_db.GetConnectionString());
    }

    /// <summary>Migrates before any host starts, so nothing (the DataProtection key ring) reads a missing table.</summary>
    private static async Task MigrateAsync(string connectionString)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connectionString).UseSnakeCaseNamingConvention().Options;
        await using var db = new AppDbContext(options, new ChangeCollector(new InMemoryHouseholdChangeFeed()));
        await db.Database.MigrateAsync();
    }

    /// <summary>A second host on the same database with different settings (for example, tight rate limits).</summary>
    public ApiFactory CreateFactory(IReadOnlyDictionary<string, string> settings, Action<IServiceCollection>? configureServices = null) =>
        new(_db.GetConnectionString(), settings, configureServices);

    /// <summary>
    /// A host on its own fresh, migrated database in the same container: for tests whose effects are global
    /// (the worker sweeps every household) and must not leak into other tests.
    /// </summary>
    public async Task<ApiFactory> CreateIsolatedFactoryAsync()
    {
        var name = "iso_" + Guid.NewGuid().ToString("N");
        await using (var admin = new NpgsqlConnection(_db.GetConnectionString()))
        {
            await admin.OpenAsync();
            await using var create = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", admin);
            await create.ExecuteNonQueryAsync();
        }

        var connection = new NpgsqlConnectionStringBuilder(_db.GetConnectionString()) { Database = name }.ConnectionString;
        await MigrateAsync(connection);
        return new ApiFactory(connection);
    }

    public async ValueTask DisposeAsync()
    {
        if (Factory is not null)
        {
            await Factory.DisposeAsync();
        }

        await _db.DisposeAsync();
    }
}
