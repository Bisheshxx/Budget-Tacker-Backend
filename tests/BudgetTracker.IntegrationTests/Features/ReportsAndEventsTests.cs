using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BudgetTracker.IntegrationTests.Infrastructure;
using Xunit;
using static BudgetTracker.IntegrationTests.Infrastructure.TestUsers;

namespace BudgetTracker.IntegrationTests.Features;

public class ReportsTests(TestHost host)
{
    private const string Food = "0195c0de-0000-7000-8000-000000000002";
    private const string Transport = "0195c0de-0000-7000-8000-000000000003";
    private const string Period = "currentStart=2026-11-01&currentEnd=2026-12-01&previousStart=2026-10-01&previousEnd=2026-11-01";
    private readonly ApiFactory _api = host.Factory;

    private static Task<HttpResponseMessage> Add(TestUser user, string date, int amount, string? categoryId = Food, string type = "expense") =>
        user.Client.PostAsJsonAsync($"/v1/households/{user.PersonalHouseholdId}/transactions", new { categoryId, type, amountCents = amount, note = (string?)null, transactionDate = date }, Ct);

    [Fact]
    public async Task Period_report_compares_slices_and_breaks_down_spend()
    {
        var user = await CreateAsync(_api);
        await Add(user, "2026-11-01", 1180);
        await Add(user, "2026-11-08", 500, Transport);
        await Add(user, "2026-11-30", 300_00, null, "income");
        await Add(user, "2026-12-01", 999); // outside: half-open
        await Add(user, "2026-10-15", 1000);

        var report = await user.Client.GetFromJsonAsync<JsonElement>($"/v1/households/{user.PersonalHouseholdId}/reports/period?{Period}", Ct);

        var expenses = report.GetProperty("comparison").GetProperty("expenses");
        Assert.Equal(1680, expenses.GetProperty("currentCents").GetInt64());
        Assert.Equal(1000, expenses.GetProperty("previousCents").GetInt64());
        Assert.Equal(0.68, expenses.GetProperty("deltaPercent").GetDouble(), 10);
        Assert.Equal(JsonValueKind.Null, report.GetProperty("comparison").GetProperty("income").GetProperty("deltaPercent").ValueKind);

        var byCategory = report.GetProperty("comparison").GetProperty("byCategory").EnumerateArray().ToList();
        Assert.Equal([Transport, Food], byCategory.Select(c => c.GetProperty("categoryId").GetString()).ToList());

        var weeks = report.GetProperty("weeks").EnumerateArray().ToList();
        Assert.Equal(5, weeks.Count);
        Assert.Equal("2026-11-29", weeks[4].GetProperty("weekStart").GetString());
        Assert.Equal("2026-12-01", weeks[4].GetProperty("weekEnd").GetString());
        Assert.Equal(1180, weeks[0].GetProperty("expensesCents").GetInt64());
        Assert.Equal(500, weeks[1].GetProperty("expensesCents").GetInt64());
        Assert.Equal(300_00, weeks[4].GetProperty("incomeCents").GetInt64());

        var spend = report.GetProperty("currentByCategory").EnumerateArray().ToList();
        Assert.Equal([Food, Transport], spend.Select(c => c.GetProperty("categoryId").GetString()).ToList());
    }

    [Theory]
    [InlineData("currentStart=2026-11-01&currentEnd=2026-11-01&previousStart=2026-10-01&previousEnd=2026-11-01")]
    [InlineData("currentStart=2026-11-01&currentEnd=2026-12-01&previousStart=2026-10-01&previousEnd=2026-09-01")]
    [InlineData("currentStart=2025-01-01&currentEnd=2026-12-01&previousStart=2026-10-01&previousEnd=2026-11-01")]
    [InlineData("currentStart=2026-11-01&currentEnd=2026-12-01")]
    public async Task Period_report_validates_the_ranges(string query)
    {
        var user = await CreateAsync(_api);
        await (await user.Client.GetAsync($"/v1/households/{user.PersonalHouseholdId}/reports/period?{query}", Ct))
            .AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "validation.failed");
    }
}

public class EventsTests(TestHost host)
{
    private readonly ApiFactory _api = host.Factory;

    /// <summary>Reads SSE frames: returns the next (event, data) pair.</summary>
    private sealed class SseReader(Stream stream) : IDisposable
    {
        private readonly StreamReader _reader = new(stream);

        public async Task<(string Event, string Data)> NextAsync(CancellationToken ct)
        {
            string? type = null, data = null;
            while (await _reader.ReadLineAsync(ct) is { } line)
            {
                if (line.Length == 0 && type is not null)
                {
                    return (type, data ?? "");
                }

                if (line.StartsWith("event: ", StringComparison.Ordinal))
                {
                    type = line["event: ".Length..];
                }
                else if (line.StartsWith("data: ", StringComparison.Ordinal))
                {
                    data = line["data: ".Length..];
                }
            }

            throw new EndOfStreamException();
        }

        public void Dispose() => _reader.Dispose();
    }

    private static async Task<(HttpResponseMessage Response, SseReader Reader)> OpenAsync(TestUser user, Guid householdId)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, $"/v1/households/{householdId}/events");
        var response = await user.Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);
        var reader = new SseReader(await response.Content.ReadAsStreamAsync(Ct));
        return (response, reader);
    }

    [Fact]
    public async Task A_member_hears_about_changes_after_they_commit()
    {
        var admin = await CreateAsync(_api);
        var member = await CreateAsync(_api);
        var group = await admin.CreateGroupAsync();
        await admin.JoinAsync(group, member);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));

        var (response, events) = await OpenAsync(member, group);
        using (response)
        using (events)
        {
            Assert.Equal("ready", (await events.NextAsync(timeout.Token)).Event);

            await admin.Client.PostAsJsonAsync($"/v1/households/{group}/transactions", new { categoryId = (string?)null, type = "expense", amountCents = 100, note = "x", transactionDate = "2026-11-10" }, Ct);

            var (type, data) = await events.NextAsync(timeout.Token);
            Assert.Equal("household.changed", type);
            var change = JsonDocument.Parse(data).RootElement;
            Assert.Equal(group, change.GetProperty("householdId").GetGuid());
            Assert.Contains("transactions", change.GetProperty("resources").EnumerateArray().Select(r => r.GetString()));

            // Another household's changes never arrive here.
            await admin.Client.PostAsJsonAsync($"/v1/households/{admin.PersonalHouseholdId}/categories", new { name = "Private", colorHex = "#000000", icon = (string?)null }, Ct);
            await admin.Client.PostAsJsonAsync($"/v1/households/{group}/categories", new { name = "Shared", colorHex = "#000000", icon = (string?)null }, Ct);
            var next = JsonDocument.Parse((await events.NextAsync(timeout.Token)).Data).RootElement;
            Assert.Equal(group, next.GetProperty("householdId").GetGuid());
            Assert.Equal(["categories"], next.GetProperty("resources").EnumerateArray().Select(r => r.GetString()).ToList());
        }
    }

    [Fact]
    public async Task A_failed_write_publishes_nothing()
    {
        var user = await CreateAsync(_api);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));

        var (response, events) = await OpenAsync(user, user.PersonalHouseholdId);
        using (response)
        using (events)
        {
            await events.NextAsync(timeout.Token);
            await user.Client.PostAsJsonAsync($"/v1/households/{user.PersonalHouseholdId}/categories", new { name = "Dup", colorHex = "#000000", icon = (string?)null }, Ct);
            Assert.Equal(HttpStatusCode.Conflict, (await user.Client.PostAsJsonAsync($"/v1/households/{user.PersonalHouseholdId}/categories", new { name = "Dup", colorHex = "#111111", icon = (string?)null }, Ct)).StatusCode);
            await user.Client.PostAsJsonAsync($"/v1/households/{user.PersonalHouseholdId}/transactions", new { categoryId = (string?)null, type = "expense", amountCents = 1, note = (string?)null, transactionDate = "2026-11-10" }, Ct);

            Assert.Equal(["categories"], Resources(await events.NextAsync(timeout.Token)));
            Assert.Equal(["transactions"], Resources(await events.NextAsync(timeout.Token)));
        }

        static List<string?> Resources((string Event, string Data) e) =>
            JsonDocument.Parse(e.Data).RootElement.GetProperty("resources").EnumerateArray().Select(r => r.GetString()).ToList();
    }

    [Fact]
    public async Task A_quiet_stream_sends_heartbeats()
    {
        var factory = host.CreateFactory(new Dictionary<string, string>());
        await using var _ = factory;
        var user = await CreateAsync(factory);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));

        var (response, events) = await OpenAsync(user, user.PersonalHouseholdId);
        using (response)
        using (events)
        {
            Assert.Equal("ready", (await events.NextAsync(timeout.Token)).Event);
            var next = events.NextAsync(timeout.Token);
            while (!next.IsCompleted)
            {
                factory.Clock.Advance(TimeSpan.FromSeconds(5));
                await Task.WhenAny(next, Task.Delay(50, timeout.Token));
            }

            Assert.Equal("heartbeat", (await next).Event);
        }
    }

    [Fact]
    public async Task The_stream_needs_a_token() =>
        Assert.Equal(HttpStatusCode.Unauthorized, (await _api.CreateClient().GetAsync($"/v1/households/{Guid.NewGuid()}/events", Ct)).StatusCode);
}
