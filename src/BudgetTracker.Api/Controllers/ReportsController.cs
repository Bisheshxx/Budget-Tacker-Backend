using BudgetTracker.Application.Reports.GetPeriodReport;
using BudgetTracker.Domain.Reports;
using Mediator;
using Microsoft.AspNetCore.Mvc;

namespace BudgetTracker.Api.Controllers;

/// <summary><c>IReportRepository</c>.</summary>
[Route(ApiRoutes.V1 + "/households/{householdId:guid}/reports")]
public sealed class ReportsController(ISender sender) : ApiControllerBase(sender)
{
    [HttpGet("period")]
    [ProducesResponseType<PeriodReport>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Period(
        Guid householdId,
        [FromQuery] DateOnly? currentStart,
        [FromQuery] DateOnly? currentEnd,
        [FromQuery] DateOnly? previousStart,
        [FromQuery] DateOnly? previousEnd,
        CancellationToken ct) =>
        FromResult(await Sender.Send(
            new GetPeriodReportQuery(householdId, currentStart ?? default, currentEnd ?? default, previousStart ?? default, previousEnd ?? default),
            ct));
}
