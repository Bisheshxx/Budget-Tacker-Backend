using BudgetTracker.Application.Abstractions.Behaviors;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Auth.ForgotPassword;

/// <summary>Always succeeds: whether the account exists is never revealed.</summary>
public sealed record ForgotPasswordCommand(string Email) : ICommand<Result>, INoTransaction;
