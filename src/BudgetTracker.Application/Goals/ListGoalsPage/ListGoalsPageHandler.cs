using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Abstractions.Persistence;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Goals.ListGoalsPage;

internal sealed class ListGoalsPageHandler(IReadDb db, ICurrentUser user, TimeProvider clock)
    : IQueryHandler<ListGoalsPageQuery, Result<Page<GoalResponse>>>
{
    private sealed record Position(DateOnly WindowStart, Guid Id);

    public async ValueTask<Result<Page<GoalResponse>>> Handle(ListGoalsPageQuery query, CancellationToken cancellationToken)
    {
        if (!Paging.TryDecode<Position>(query.Cursor, out var after))
        {
            return Paging.InvalidCursor;
        }

        var actor = user.Id;
        var ledger = await GoalReads.LedgerAsync(db, actor, clock.GetUtcNow(), cancellationToken);
        if (ledger is null)
        {
            return GoalReads.NoPersonalHousehold;
        }

        var rows = db.Goals.Where(g => g.UserId == actor);
        if (after is not null)
        {
            rows = rows.Where(g => g.WindowStart < after.WindowStart || (g.WindowStart == after.WindowStart && g.Id.CompareTo(after.Id) < 0));
        }

        var items = await GoalReads.ToResponsesAsync(
            db,
            rows.OrderByDescending(g => g.WindowStart).ThenByDescending(g => g.Id).Take(query.Limit + 1),
            ledger,
            cancellationToken);

        var next = items.Count > query.Limit ? Paging.Encode(new Position(items[query.Limit - 1].WindowStart, items[query.Limit - 1].Id)) : null;
        return new Page<GoalResponse>(items.Take(query.Limit).ToList(), next);
    }
}
