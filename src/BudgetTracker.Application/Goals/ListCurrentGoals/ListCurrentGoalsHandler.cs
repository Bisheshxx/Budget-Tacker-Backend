using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Abstractions.Persistence;
using BudgetTracker.Domain.Goals;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Goals.ListCurrentGoals;

internal sealed class ListCurrentGoalsHandler(IReadDb db, ICurrentUser user, TimeProvider clock)
    : IQueryHandler<ListCurrentGoalsQuery, Result<IReadOnlyList<CurrentGoalWindowResponse>>>
{
    public async ValueTask<Result<IReadOnlyList<CurrentGoalWindowResponse>>> Handle(ListCurrentGoalsQuery query, CancellationToken cancellationToken)
    {
        var actor = user.Id;
        var ledger = await GoalReads.LedgerAsync(db, actor, clock.GetUtcNow(), cancellationToken);
        if (ledger is null)
        {
            return GoalReads.NoPersonalHousehold;
        }

        // The goal for each cadence is the one whose window starts where today's window starts: the same key the
        // unique index uses, so it is exactly the goal that blocks a new one.
        var windows = Enum.GetValues<GoalCadence>()
            .Select(c => (Cadence: c, Window: GoalWindow.For(c, ledger.Today, ledger.PeriodStartDay)))
            .ToList();
        var starts = windows.Select(w => w.Window.Start).ToList();

        var candidates = await GoalReads.ToResponsesAsync(
            db,
            db.Goals.Where(g => g.UserId == actor && starts.Contains(g.WindowStart)),
            ledger,
            cancellationToken);

        return windows
            .Select(w => new CurrentGoalWindowResponse(
                w.Cadence,
                w.Window.Start,
                w.Window.End,
                candidates.SingleOrDefault(g => g.Cadence == w.Cadence && g.WindowStart == w.Window.Start)))
            .ToList();
    }
}
