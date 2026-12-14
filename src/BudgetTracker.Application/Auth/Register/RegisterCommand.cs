using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Auth.Register;

/// <summary>
/// Sign up. One transaction creates the account, the profile, the Personal household and its Admin membership;
/// the confirmation email goes out after the commit. <c>TimeZone</c> seeds the Personal household (UTC if omitted).
/// </summary>
public sealed record RegisterCommand(string Email, string Password, string? TimeZone) : ICommand<Result<RegisterResponse>>;
