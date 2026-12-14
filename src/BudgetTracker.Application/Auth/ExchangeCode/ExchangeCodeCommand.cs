using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Auth.ExchangeCode;

/// <summary>Trades the one-time code from the Google callback for tokens. Single use; expires after 60 seconds.</summary>
public sealed record ExchangeCodeCommand(string Code) : ICommand<Result<AuthTokensResponse>>;
