using BudgetTracker.Domain.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace BudgetTracker.Application.Abstractions.Events;

/// <summary>Reacts to a domain event after the command that raised it has committed.</summary>
public interface IDomainEventConsumer<in TEvent>
    where TEvent : IDomainEvent
{
    Task HandleAsync(TEvent domainEvent, CancellationToken cancellationToken);
}

/// <summary>
/// Runs the handlers for events raised by a committed command. The command has already succeeded, so a failing
/// handler is logged and does not change the response (the hourly recurring sweep and "resend" cover retries).
/// </summary>
public sealed partial class DomainEventDispatcher(IServiceProvider services, ILogger<DomainEventDispatcher> logger)
{
    public async Task DispatchAsync(IEnumerable<IDomainEvent> events, CancellationToken cancellationToken)
    {
        foreach (var domainEvent in events)
        {
            var handlerType = typeof(IDomainEventConsumer<>).MakeGenericType(domainEvent.GetType());
            foreach (var handler in services.GetServices(handlerType))
            {
                try
                {
                    var method = handlerType.GetMethod(nameof(IDomainEventConsumer<IDomainEvent>.HandleAsync))!;
                    await (Task)method.Invoke(handler, [domainEvent, cancellationToken])!;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    LogHandlerFailed(ex, domainEvent.GetType().Name);
                }
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Domain event handler failed for {EventType}")]
    private partial void LogHandlerFailed(Exception exception, string eventType);
}
