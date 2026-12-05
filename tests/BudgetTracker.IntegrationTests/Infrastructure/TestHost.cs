using Testcontainers.PostgreSql;
using Xunit;

[assembly: AssemblyFixture(typeof(BudgetTracker.IntegrationTests.Infrastructure.TestHost))]

namespace BudgetTracker.IntegrationTests.Infrastructure;

/// <summary>One Postgres container and one API host for the whole test run.</summary>
public sealed class TestHost : IAsyncLifetime
{
    private readonly PostgreSqlContainer _db = new PostgreSqlBuilder("postgres:17").Build();

    public ApiFactory Factory { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        await _db.StartAsync();
        Factory = new ApiFactory(_db.GetConnectionString());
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
