using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Auth.GetSession;

public sealed record GetSessionQuery : IQuery<Result<SessionResponse>>;
