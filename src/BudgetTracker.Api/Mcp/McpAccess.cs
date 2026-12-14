using BudgetTracker.Application.Abstractions.Authorization;
using BudgetTracker.Domain.Households;
using ModelContextProtocol.Protocol;

namespace BudgetTracker.Api.Mcp;

/// <summary>
/// The membership check for MCP tools, the counterpart of the REST <c>HouseholdMemberFilter</c> (MVC filters do not
/// run for MCP). Every tool that takes a <c>householdId</c> calls it before sending anything; the answer for a
/// non-member (or a missing household) is <c>household.not-a-member</c>. The isolation coverage test enforces it.
/// </summary>
public sealed class McpAccess(IHouseholdAccess access)
{
    /// <summary>Null when the caller is an active member; otherwise the error result to return.</summary>
    public async Task<CallToolResult?> RequireMemberAsync(Guid householdId, CancellationToken cancellationToken) =>
        await access.FindAsync(householdId, cancellationToken) is null
            ? McpResults.Failure(HouseholdErrors.NotAMember)
            : null;
}
