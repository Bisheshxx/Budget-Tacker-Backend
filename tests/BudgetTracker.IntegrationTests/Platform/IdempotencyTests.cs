using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BudgetTracker.IntegrationTests.Infrastructure;
using Xunit;
using static BudgetTracker.IntegrationTests.Infrastructure.TestUsers;

namespace BudgetTracker.IntegrationTests.Platform;

public class IdempotencyTests(TestHost host)
{
    private readonly ApiFactory _api = host.Factory;

    private static HttpRequestMessage CreateGroup(string key, string name = "Flat") => new(HttpMethod.Post, "/v1/households")
    {
        Content = JsonContent.Create(new { name, currency = "NZD", periodStartDay = 1, timeZone = "UTC" }),
        Headers = { { "Idempotency-Key", key } },
    };

    [Fact]
    public async Task Same_key_and_request_replays_the_first_response()
    {
        var user = await CreateAsync(_api);
        var key = Guid.NewGuid().ToString();

        var first = await user.Client.SendAsync(CreateGroup(key), Ct);
        var second = await user.Client.SendAsync(CreateGroup(key), Ct);

        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.Equal("true", second.Headers.GetValues("Idempotent-Replayed").Single());
        Assert.Equal(first.Headers.Location, second.Headers.Location);
        Assert.Equal((await first.JsonAsync()).GetProperty("id").GetGuid(), (await second.JsonAsync()).GetProperty("id").GetGuid());

        var groups = await user.Client.GetFromJsonAsync<JsonElement>("/v1/households", Ct);
        Assert.Equal(2, groups.GetArrayLength());
    }

    [Fact]
    public async Task Same_key_with_a_different_request_is_422()
    {
        var user = await CreateAsync(_api);
        var key = Guid.NewGuid().ToString();
        await user.Client.SendAsync(CreateGroup(key), Ct);

        var response = await user.Client.SendAsync(CreateGroup(key, "Other"), Ct);

        await response.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "idempotency.key-reuse");
    }

    [Fact]
    public async Task Keys_are_per_user()
    {
        var a = await CreateAsync(_api);
        var b = await CreateAsync(_api);
        var key = Guid.NewGuid().ToString();

        await a.Client.SendAsync(CreateGroup(key), Ct);
        var theirs = await b.Client.SendAsync(CreateGroup(key), Ct);

        Assert.Equal(HttpStatusCode.Created, theirs.StatusCode);
        Assert.False(theirs.Headers.Contains("Idempotent-Replayed"));
    }

    [Fact]
    public async Task A_too_short_key_is_422()
    {
        var user = await CreateAsync(_api);
        var response = await user.Client.SendAsync(CreateGroup("short"), Ct);
        await response.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "validation.failed");
    }

    [Fact]
    public async Task Failures_are_replayed_too()
    {
        var user = await CreateAsync(_api);
        var key = Guid.NewGuid().ToString();
        var bad = new { name = "Flat", currency = "NZD", periodStartDay = 1, timeZone = "Mars/Olympus" };

        var first = await user.Client.SendAsync(new HttpRequestMessage(HttpMethod.Post, "/v1/households") { Content = JsonContent.Create(bad), Headers = { { "Idempotency-Key", key } } }, Ct);
        var second = await user.Client.SendAsync(new HttpRequestMessage(HttpMethod.Post, "/v1/households") { Content = JsonContent.Create(bad), Headers = { { "Idempotency-Key", key } } }, Ct);

        await first.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "household.time-zone-unknown");
        await second.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, "household.time-zone-unknown");
    }
}
