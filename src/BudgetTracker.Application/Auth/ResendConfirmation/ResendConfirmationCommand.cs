using BudgetTracker.Application.Abstractions.Behaviors;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Auth.ResendConfirmation;

/// <summary>Always succeeds: whether the account exists is never revealed.</summary>
public sealed record ResendConfirmationCommand(string Email) : ICommand<Result>, INoTransaction;
