using BudgetTracker.Application.Abstractions;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Goals.ListGoalsPage;

/// <summary>The caller's goals, newest window first, keyset on <c>(windowStart, id)</c>.</summary>
public sealed record ListGoalsPageQuery(int Limit, string? Cursor) : IQuery<Result<Page<GoalResponse>>>;
