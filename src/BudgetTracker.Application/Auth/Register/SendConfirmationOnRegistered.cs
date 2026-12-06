using BudgetTracker.Application.Abstractions.Events;
using BudgetTracker.Domain.Profiles;

namespace BudgetTracker.Application.Auth.Register;

/// <summary>After the account is committed, email the confirmation link.</summary>
internal sealed class SendConfirmationOnRegistered(IIdentityService identity) : IDomainEventConsumer<UserRegistered>
{
    public Task HandleAsync(UserRegistered domainEvent, CancellationToken cancellationToken) =>
        identity.SendConfirmationAsync(domainEvent.UserId, cancellationToken);
}
