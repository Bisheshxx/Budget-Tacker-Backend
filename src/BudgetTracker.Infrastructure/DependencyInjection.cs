using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Abstractions.Persistence;
using BudgetTracker.Application.Auth;
using BudgetTracker.Application.OAuth;
using BudgetTracker.Application.Recurring;
using BudgetTracker.Domain.Categories;
using BudgetTracker.Domain.Goals;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.Profiles;
using BudgetTracker.Domain.Recurring;
using BudgetTracker.Domain.Transactions;
using BudgetTracker.Infrastructure.Email;
using BudgetTracker.Infrastructure.Goals;
using BudgetTracker.Infrastructure.Idempotency;
using BudgetTracker.Infrastructure.Identity;
using BudgetTracker.Infrastructure.OAuth;
using BudgetTracker.Infrastructure.Persistence;
using BudgetTracker.Infrastructure.Realtime;
using BudgetTracker.Infrastructure.Recurring;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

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
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddScoped<IReadDb>(sp => sp.GetRequiredService<AppDbContext>());

        services.AddScoped<IHouseholdRepository, HouseholdRepository>();
        services.AddScoped<IUserProfileRepository, UserProfileRepository>();
        services.AddScoped<ICategoryRepository, CategoryRepository>();
        services.AddScoped<ITransactionRepository, TransactionRepository>();
        services.AddScoped<IRecurringTransactionRepository, RecurringTransactionRepository>();
        services.AddScoped<IRecurringOccurrenceRepository, RecurringOccurrenceRepository>();
        services.AddScoped<IOccurrencePoster, OccurrencePoster>();
        services.AddScoped<IGoalRepository, GoalRepository>();

        // Server-owned auto-posting (hourly sweep). Tests disable it and drive sweeps directly.
        services.AddOptions<RecurringOptions>().BindConfiguration(RecurringOptions.Section);
        services.AddSingleton<RecurringReconcileWorker>();
        services.AddHostedService(sp => sp.GetRequiredService<RecurringReconcileWorker>());

        // Opt-in congratulation emails for met Goals (hourly sweep). Tests disable it and drive sweeps directly.
        services.AddOptions<GoalEmailOptions>().BindConfiguration(GoalEmailOptions.Section);
        services.AddSingleton<GoalCongratulationWorker>();
        services.AddHostedService(sp => sp.GetRequiredService<GoalCongratulationWorker>());

        services.AddHealthChecks().AddDbContextCheck<AppDbContext>("database", tags: ["ready"]);

        // "Today" must never come from the server clock directly; tests pin this.
        services.AddSingleton(TimeProvider.System);

        AddIdentity(services);

        services.AddSingleton<IHouseholdChangeFeed, InMemoryHouseholdChangeFeed>();
        services.AddScoped<ChangeCollector>();
        services.AddSingleton<IdempotencyStore>();

        services.AddOptions<EmailOptions>()
            .BindConfiguration(EmailOptions.Section)
            .Validate(
                o => o.Sender != "smtp" || o.SmtpConfigured,
                "Email:Sender is smtp but Email:Smtp:Username, Email:Smtp:Password or Email:FromAddress is missing (user-secrets or environment).")
            .ValidateOnStart();
        services.AddScoped<IEmailSender>(sp =>
            sp.GetRequiredService<IOptions<EmailOptions>>().Value.Sender switch
            {
                "smtp" => ActivatorUtilities.CreateInstance<SmtpEmailSender>(sp),
                "file" => ActivatorUtilities.CreateInstance<FileEmailSender>(sp),
                _ => ActivatorUtilities.CreateInstance<UnconfiguredEmailSender>(sp),
            });

        return services;
    }

    private static void AddIdentity(IServiceCollection services)
    {
        services.AddOptions<JwtOptions>()
            .BindConfiguration(JwtOptions.Section)
            .Validate(o => o.SigningKey.Length >= 32, "Jwt:SigningKey must be at least 32 characters (user-secrets or environment).")
            .ValidateOnStart();
        services.AddOptions<AppLinkOptions>()
            .BindConfiguration(AppLinkOptions.Section)
            .Validate(o => Uri.TryCreate(o.FrontendBaseUrl, UriKind.Absolute, out _), "App:FrontendBaseUrl must be an absolute URL.")
            .ValidateOnStart();

        // Identity core only: no cookie schemes are registered (no auth cookies anywhere).
        services
            .AddIdentityCore<AppUser>(o =>
            {
                o.User.RequireUniqueEmail = true;
                o.Password.RequiredLength = 8;
                o.Password.RequireDigit = false;
                o.Password.RequireLowercase = false;
                o.Password.RequireUppercase = false;
                o.Password.RequireNonAlphanumeric = false;
                o.Password.RequiredUniqueChars = 1;
                o.Lockout.AllowedForNewUsers = true;
                o.Lockout.MaxFailedAccessAttempts = 5;
                o.Lockout.DefaultLockoutTimeSpan = IdentityService.LockoutWindow;
                o.SignIn.RequireConfirmedEmail = true;
                o.Tokens.PasswordResetTokenProvider = PasswordResetTokenProvider.ProviderName;
            })
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders()
            .AddTokenProvider<PasswordResetTokenProvider>(PasswordResetTokenProvider.ProviderName);
        services.Configure<PasswordResetTokenProviderOptions>(_ => { });

        // Email-link tokens must survive restarts and work across instances: keep the key ring in the database.
        services.AddDataProtection().SetApplicationName("BudgetTracker").PersistKeysToDbContext<AppDbContext>();

        services.AddScoped<IIdentityService, IdentityService>();
        services.AddScoped<ITokenService, TokenService>();
        services.AddSingleton<IExchangeCodeStore, ExchangeCodeStore>();

        // OAuth 2.1 authorization server for the MCP endpoint (docs/endpoints.md section 15).
        services.AddOptions<PublicUrlOptions>()
            .BindConfiguration(PublicUrlOptions.Section)
            .Validate(o => Uri.TryCreate(o.PublicBaseUrl, UriKind.Absolute, out _), "App:PublicBaseUrl must be an absolute URL (the API's public origin).")
            .ValidateOnStart();
        services.AddSingleton<IOAuthServer, OAuthServer>();
        services.AddScoped<IOAuthClientStore, OAuthClientStore>();
        services.AddSingleton<IAuthorizationCodeStore, AuthorizationCodeStore>();
    }
}
