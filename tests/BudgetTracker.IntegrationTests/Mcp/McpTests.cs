using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BudgetTracker.IntegrationTests.Infrastructure;
using Xunit;
using static BudgetTracker.IntegrationTests.Infrastructure.TestUsers;

namespace BudgetTracker.IntegrationTests.Mcp;

public class McpTests(TestHost host)
{
    private readonly ApiFactory _api = host.Factory;

    private static object NewTransaction(Guid householdId, string key, int amountCents = 1250, Guid? categoryId = null) => new
    {
        householdId,
        type = "expense",
        amountCents,
        transactionDate = "2026-11-17",
        idempotencyKey = key,
        categoryId,
        note = "Groceries",
    };

    private static string NewKey() => Guid.NewGuid().ToString();

    private static async Task<JsonElement> LedgerAsync(TestUser user, Guid householdId) =>
        await user.Client.GetFromJsonAsync<JsonElement>($"/v1/households/{householdId}/transactions/range?start=2026-01-01&end=2027-01-01", Ct);

    [Fact]
    public async Task Lists_the_tools()
    {
        var user = await CreateAsync(_api);
        await using var mcp = await McpTestClient.ConnectAsync(user);

        var tools = await mcp.ListToolsAsync(cancellationToken: Ct);

        Assert.Equal(["create_transaction", "list_categories", "list_households", "list_transactions"], tools.Select(t => t.Name).Order().ToArray());
        var create = tools.Single(t => t.Name == "create_transaction");
        var required = create.JsonSchema.GetProperty("required").EnumerateArray().Select(e => e.GetString()).ToList();
        Assert.DoesNotContain("idempotencyKey", required);
        Assert.DoesNotContain("categoryId", required);
        Assert.True(create.JsonSchema.GetProperty("properties").TryGetProperty("idempotencyKey", out _));
    }

    [Fact]
    public async Task Lists_the_callers_households_and_categories()
    {
        var user = await CreateAsync(_api);
        await using var mcp = await McpTestClient.ConnectAsync(user);

        var households = (await mcp.CallAsync("list_households", new { })).Ok().GetProperty("households");
        var personal = Assert.Single(households.EnumerateArray());
        Assert.Equal(user.PersonalHouseholdId, personal.GetProperty("id").GetGuid());
        Assert.Equal("Pacific/Auckland", personal.GetProperty("timeZone").GetString());

        var categories = (await mcp.CallAsync("list_categories", new { householdId = user.PersonalHouseholdId })).Ok().GetProperty("categories");
        Assert.True(categories.GetArrayLength() > 0);
    }

    [Fact]
    public async Task Creates_a_transaction_authored_by_the_token_user()
    {
        var user = await CreateAsync(_api);
        await using var mcp = await McpTestClient.ConnectAsync(user);

        var created = (await mcp.CallAsync("create_transaction", NewTransaction(user.PersonalHouseholdId, NewKey()))).Ok();

        Assert.Equal(1250, created.GetProperty("amountCents").GetInt32());
        Assert.Equal("expense", created.GetProperty("type").GetString());
        Assert.Equal(user.Id, created.GetProperty("createdBy").GetGuid());
        var row = Assert.Single((await LedgerAsync(user, user.PersonalHouseholdId)).EnumerateArray());
        Assert.Equal(created.GetProperty("id").GetGuid(), row.GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Without_a_key_each_call_creates_a_transaction()
    {
        var user = await CreateAsync(_api);
        await using var mcp = await McpTestClient.ConnectAsync(user);
        var noKey = new { householdId = user.PersonalHouseholdId, type = "expense", amountCents = 1250, transactionDate = "2026-11-17", note = "Groceries" };

        var first = (await mcp.CallAsync("create_transaction", noKey)).Ok();
        var second = (await mcp.CallAsync("create_transaction", noKey)).Ok();

        Assert.NotEqual(first.GetProperty("id").GetGuid(), second.GetProperty("id").GetGuid());
        Assert.Equal(2, (await LedgerAsync(user, user.PersonalHouseholdId)).GetArrayLength());
    }

    [Fact]
    public async Task A_retry_with_the_same_key_replays_instead_of_duplicating()
    {
        var user = await CreateAsync(_api);
        await using var mcp = await McpTestClient.ConnectAsync(user);
        var key = NewKey();

        var first = await mcp.CallAsync("create_transaction", NewTransaction(user.PersonalHouseholdId, key));
        var second = await mcp.CallAsync("create_transaction", NewTransaction(user.PersonalHouseholdId, key));

        Assert.Equal(first.Ok().GetProperty("id").GetGuid(), second.Ok().GetProperty("id").GetGuid());
        Assert.Contains("Replayed", second.Text(), StringComparison.Ordinal);
        Assert.Single((await LedgerAsync(user, user.PersonalHouseholdId)).EnumerateArray());
    }

    [Fact]
    public async Task Different_keys_create_separate_transactions()
    {
        var user = await CreateAsync(_api);
        await using var mcp = await McpTestClient.ConnectAsync(user);

        (await mcp.CallAsync("create_transaction", NewTransaction(user.PersonalHouseholdId, NewKey()))).Ok();
        (await mcp.CallAsync("create_transaction", NewTransaction(user.PersonalHouseholdId, NewKey()))).Ok();

        Assert.Equal(2, (await LedgerAsync(user, user.PersonalHouseholdId)).GetArrayLength());
    }

    [Fact]
    public async Task The_same_key_with_different_arguments_is_key_reuse()
    {
        var user = await CreateAsync(_api);
        await using var mcp = await McpTestClient.ConnectAsync(user);
        var key = NewKey();
        (await mcp.CallAsync("create_transaction", NewTransaction(user.PersonalHouseholdId, key))).Ok();

        var reused = await mcp.CallAsync("create_transaction", NewTransaction(user.PersonalHouseholdId, key, amountCents: 999));

        Assert.Equal("idempotency.key-reuse", reused.ErrorCode());
        Assert.Single((await LedgerAsync(user, user.PersonalHouseholdId)).EnumerateArray());
    }

    [Fact]
    public async Task An_mcp_key_never_replays_a_rest_request_with_the_same_key()
    {
        var user = await CreateAsync(_api);
        await using var mcp = await McpTestClient.ConnectAsync(user);
        var key = NewKey();
        var rest = new HttpRequestMessage(HttpMethod.Post, $"/v1/households/{user.PersonalHouseholdId}/transactions")
        {
            Content = JsonContent.Create(new { categoryId = (Guid?)null, type = "expense", amountCents = 1250, note = "Groceries", transactionDate = "2026-11-17" }),
            Headers = { { "Idempotency-Key", key } },
        };
        Assert.Equal(HttpStatusCode.Created, (await user.Client.SendAsync(rest, Ct)).StatusCode);

        var viaMcp = await mcp.CallAsync("create_transaction", NewTransaction(user.PersonalHouseholdId, key));

        Assert.Equal("idempotency.key-reuse", viaMcp.ErrorCode());
    }

    [Theory]
    [InlineData("short")]
    [InlineData("0123456789012345678901234567890123456789012345678901234567890123456789")]
    public async Task A_key_of_the_wrong_length_is_a_validation_error(string key)
    {
        var user = await CreateAsync(_api);
        await using var mcp = await McpTestClient.ConnectAsync(user);

        var result = await mcp.CallAsync("create_transaction", NewTransaction(user.PersonalHouseholdId, key));

        Assert.Equal("validation.failed", result.ErrorCode());
        Assert.Equal(0, (await LedgerAsync(user, user.PersonalHouseholdId)).GetArrayLength());
    }

    [Fact]
    public async Task Invalid_fields_use_the_registry_codes_and_are_replayed_too()
    {
        var user = await CreateAsync(_api);
        await using var mcp = await McpTestClient.ConnectAsync(user);
        var key = NewKey();

        var first = await mcp.CallAsync("create_transaction", NewTransaction(user.PersonalHouseholdId, key, amountCents: 0));
        var second = await mcp.CallAsync("create_transaction", NewTransaction(user.PersonalHouseholdId, key, amountCents: 0));

        Assert.Equal("validation.failed", first.ErrorCode());
        Assert.Equal("validation.failed", second.ErrorCode());
        Assert.Contains("Replayed", second.Text(), StringComparison.Ordinal);
        Assert.Equal(0, (await LedgerAsync(user, user.PersonalHouseholdId)).GetArrayLength());
    }

    [Fact]
    public async Task Another_households_category_is_unavailable()
    {
        var user = await CreateAsync(_api);
        var other = await CreateAsync(_api);
        var theirs = await other.Client.PostAsJsonAsync($"/v1/households/{other.PersonalHouseholdId}/categories", new { name = "Theirs", colorHex = "#123456", icon = (string?)null }, Ct);
        var categoryId = (await theirs.JsonAsync()).GetProperty("id").GetGuid();
        await using var mcp = await McpTestClient.ConnectAsync(user);

        var result = await mcp.CallAsync("create_transaction", NewTransaction(user.PersonalHouseholdId, NewKey(), categoryId: categoryId));

        Assert.Equal("transaction.category-unavailable", result.ErrorCode());
    }

    [Fact]
    public async Task Lists_the_transactions_of_the_given_days_inclusive()
    {
        var user = await CreateAsync(_api);
        await using var mcp = await McpTestClient.ConnectAsync(user);
        foreach (var date in new[] { "2026-11-16", "2026-11-17", "2026-11-18" })
        {
            (await mcp.CallAsync("create_transaction", new { householdId = user.PersonalHouseholdId, type = "expense", amountCents = 1250, transactionDate = date })).Ok();
        }

        var oneDay = (await mcp.CallAsync("list_transactions", new { householdId = user.PersonalHouseholdId, startDate = "2026-11-17", endDate = "2026-11-17" }))
            .Ok().GetProperty("transactions");
        var twoDays = (await mcp.CallAsync("list_transactions", new { householdId = user.PersonalHouseholdId, startDate = "2026-11-17", endDate = "2026-11-18" }))
            .Ok().GetProperty("transactions");

        var row = Assert.Single(oneDay.EnumerateArray());
        Assert.Equal("2026-11-17", row.GetProperty("transactionDate").GetString());
        Assert.Equal(1250, row.GetProperty("amountCents").GetInt32());
        Assert.Equal(["2026-11-17", "2026-11-18"], twoDays.EnumerateArray().Select(t => t.GetProperty("transactionDate").GetString()).ToArray());
    }

    [Fact]
    public async Task An_end_before_the_start_is_a_validation_error()
    {
        var user = await CreateAsync(_api);
        await using var mcp = await McpTestClient.ConnectAsync(user);

        var result = await mcp.CallAsync("list_transactions", new { householdId = user.PersonalHouseholdId, startDate = "2026-11-17", endDate = "2026-11-16" });

        Assert.Equal("validation.failed", result.ErrorCode());
    }

    [Fact]
    public async Task Without_a_token_the_endpoint_is_401()
    {
        var response = await _api.CreateClient().PostAsJsonAsync("/mcp", new { jsonrpc = "2.0", id = 1, method = "tools/list" }, Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Api_tokens_are_refused_unless_enabled()
    {
        await using var strict = host.CreateFactory(new Dictionary<string, string> { ["Mcp:AcceptApiTokens"] = "false" });
        var user = await CreateAsync(strict);

        var response = await user.Client.PostAsJsonAsync("/mcp", new { jsonrpc = "2.0", id = 1, method = "tools/list" }, Ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
