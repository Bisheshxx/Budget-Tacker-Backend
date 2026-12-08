using System.ComponentModel;
using BudgetTracker.Application.Categories.ListCategories;
using Mediator;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace BudgetTracker.Api.Mcp;

[McpServerToolType]
public sealed class CategoryTools(ISender sender, McpAccess access)
{
    [McpServerTool(Name = "list_categories", Title = "List categories", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description(
        "Lists the categories usable in a household: the built-in system categories plus the household's own. " +
        "Use it to pick a categoryId for create_transaction.")]
    public async Task<CallToolResult> ListCategories(
        [Description("The household id, from list_households.")] Guid householdId,
        CancellationToken cancellationToken)
    {
        if (await access.RequireMemberAsync(householdId, cancellationToken) is { } denied)
        {
            return denied;
        }

        var result = await sender.Send(new ListCategoriesQuery(householdId), cancellationToken);
        return result.IsFailure ? McpResults.Failure(result.Error) : McpResults.Success(new { categories = result.Value });
    }
}
