using System.ComponentModel;
using BudgetTracker.Application.Households.ListHouseholds;
using Mediator;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace BudgetTracker.Api.Mcp;

[McpServerToolType]
public sealed class HouseholdTools(ISender sender)
{
    [McpServerTool(Name = "list_households", Title = "List households", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description(
        "Lists the households (ledgers) the signed-in user belongs to: their Personal household and any shared groups. " +
        "Returns each one's id, name, currency, time zone, period start day and the user's role. " +
        "Call this first to get the householdId the other tools need; use the time zone to work out today's date there. " +
        "Unless the user names a group, the household to use is the one with isPersonal = true.")]
    public async Task<CallToolResult> ListHouseholds(CancellationToken cancellationToken)
    {
        var result = await sender.Send(new ListHouseholdsQuery(), cancellationToken);
        return result.IsFailure ? McpResults.Failure(result.Error) : McpResults.Success(new { households = result.Value });
    }
}
