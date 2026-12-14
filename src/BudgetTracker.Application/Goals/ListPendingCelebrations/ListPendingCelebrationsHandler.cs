using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Abstractions.Persistence;
using BudgetTracker.Domain.Goals;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Goals.ListPendingCelebrations;

internal sealed class ListPendingCelebrationsHandler(IReadDb db, ICurrentUser user, TimeProvider clock)
    : IQueryHandler<ListPendingCelebrationsQuery, Result<IReadOnlyList<GoalResponse>>>
{
    public async ValueTask<Result<IReadOnlyList<GoalResponse>>> Handle(ListPendingCelebrationsQuery query, CancellationToken cancellationToken)
    {
        var actor = user.Id;
        var ledger = await GoalReads.LedgerAsync(db, actor, clock.GetUtcNow(), cancellationToken);
        if (ledger is null)
        {
            return GoalReads.NoPersonalHousehold;
        }

        var today = ledger.Today;
        var ended = await GoalReads.ToResponsesAsync(
            db,
            db.Goals.Where(g => g.UserId == actor && g.CelebratedAt == null && g.WindowEnd <= today).OrderBy(g => g.WindowEnd).ThenBy(g => g.Cadence),
            ledger,
            cancellationToken);

        return ended.Where(g => g.Status == GoalStatus.Met).ToList();
    }
}
