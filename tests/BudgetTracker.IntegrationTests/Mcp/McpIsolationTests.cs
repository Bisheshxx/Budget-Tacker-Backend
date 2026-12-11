using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using BudgetTracker.Api.Mcp;
using BudgetTracker.IntegrationTests.Isolation;
using ModelContextProtocol.Server;
using Xunit;
using static BudgetTracker.IntegrationTests.Infrastructure.TestUsers;

namespace BudgetTracker.IntegrationTests.Mcp;

/// <summary>
/// The MCP counterpart of <see cref="IsolationMatrix"/>: every tool that takes a <c>householdId</c> has a case where
/// an outsider aims it at household A and gets <c>household.not-a-member</c>. <see cref="Every_household_tool_has_an_isolation_case"/>
/// fails when a new tool is added without one (<see cref="MatrixCoverageTests"/> only sees HTTP routes).
/// </summary>
public class McpIsolationTests(IsolationWorld world) : IClassFixture<IsolationWorld>
{
    private static readonly IReadOnlyDictionary<string, Func<IsolationWorld, object>> Cases = new Dictionary<string, Func<IsolationWorld, object>>
    {
        ["list_categories"] = w => new { householdId = w.HouseholdId },
        ["list_transactions"] = w => new { householdId = w.HouseholdId, startDate = "2026-01-01", endDate = "2026-12-31" },
        ["create_transaction"] = w => new
        {
            householdId = w.HouseholdId,
            type = "income",
            amountCents = 1,
            transactionDate = "2026-11-11",
            idempotencyKey = Guid.NewGuid().ToString(),
            note = "Hijacked",
        },
    };

    public static TheoryData<string> Tools => new(Cases.Keys);

    [Theory]
    [MemberData(nameof(Tools))]
    public async Task A_non_member_can_never_read_or_write_another_household(string tool)
    {
        await using var mcp = await McpTestClient.ConnectAsync(world.Outsider);

        var result = await mcp.CallAsync(tool, Cases[tool](world));

        Assert.Equal("household.not-a-member", result.ErrorCode());
    }

    [Fact]
    public async Task The_household_is_untouched_afterwards()
    {
        await using var mcp = await McpTestClient.ConnectAsync(world.Outsider);
        foreach (var (tool, args) in Cases)
        {
            await mcp.CallAsync(tool, args(world));
        }

        var ledger = await world.Owner.Client.GetFromJsonAsync<JsonElement>($"/v1/households/{world.HouseholdId}/transactions/range?start=2026-01-01&end=2027-01-01", Ct);
        Assert.DoesNotContain(ledger.EnumerateArray(), t => t.GetProperty("note").GetString() == "Hijacked");
    }

    [Fact]
    public async Task A_non_member_does_not_see_the_household_listed()
    {
        await using var mcp = await McpTestClient.ConnectAsync(world.Outsider);

        var households = (await mcp.CallAsync("list_households", new { })).Ok().GetProperty("households");

        Assert.DoesNotContain(households.EnumerateArray(), h => h.GetProperty("id").GetGuid() == world.HouseholdId);
    }

    [Fact]
    public void Every_household_tool_has_an_isolation_case()
    {
        var scoped = typeof(McpSetup).Assembly.GetTypes()
            .Where(t => t.GetCustomAttribute<McpServerToolTypeAttribute>() is not null)
            .SelectMany(t => t.GetMethods())
            .Select(m => (Tool: m.GetCustomAttribute<McpServerToolAttribute>(), Method: m))
            .Where(x => x.Tool is not null && x.Method.GetParameters().Any(p => p.Name == "householdId"))
            .Select(x => x.Tool!.Name!)
            .ToList();

        Assert.Contains("create_transaction", scoped);
        var missing = scoped.Where(name => !Cases.ContainsKey(name)).ToList();
        Assert.True(missing.Count == 0, "Add an McpIsolationTests case for: " + string.Join(", ", missing));
    }
}
