using BudgetTracker.Application.Abstractions.Authorization;
using BudgetTracker.Application.Abstractions.Behaviors;
using BudgetTracker.Application.Abstractions.Events;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace BudgetTracker.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        // Source-generated mediator: commands, queries and notifications are discovered at compile time.
        // Pipeline order is outermost first: validate, then (commands only) the unit of work.
        services.AddMediator(options =>
        {
            options.ServiceLifetime = ServiceLifetime.Scoped;
            options.PipelineBehaviors = [typeof(ValidationBehavior<,>), typeof(UnitOfWorkBehavior<,>)];
        });

        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly, includeInternalTypes: true);

        services.AddScoped<IHouseholdAccess, HouseholdAccess>();
        services.AddScoped<DomainEventDispatcher>();
        services.AddScoped<Recurring.IRecurringReconciler, Recurring.ReconcileService>();

        // Domain event handlers: every closed IDomainEventConsumer<T> in this assembly.
        var handlerTypes = typeof(DependencyInjection).Assembly.GetTypes()
            .Where(t => t is { IsAbstract: false, IsInterface: false })
            .SelectMany(t => t.GetInterfaces()
                .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IDomainEventConsumer<>))
                .Select(i => (Service: i, Implementation: t)));
        foreach (var (service, implementation) in handlerTypes)
        {
            services.AddScoped(service, implementation);
        }

        return services;
    }
}
