using BudgetTracker.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BudgetTracker.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        // The connection string is read lazily so hosts and tests can override configuration.
        services.AddDbContext<AppDbContext>((sp, options) =>
            options
                .UseNpgsql(sp.GetRequiredService<IConfiguration>().GetConnectionString("Default"))
                .UseSnakeCaseNamingConvention());

        services.AddHealthChecks().AddDbContextCheck<AppDbContext>("database", tags: ["ready"]);

        // "Today" must never come from the server clock directly; tests pin this.
        services.AddSingleton(TimeProvider.System);

        return services;
    }
}
