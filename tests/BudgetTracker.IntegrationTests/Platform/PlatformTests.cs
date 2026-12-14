using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BudgetTracker.IntegrationTests.Infrastructure;
using Xunit;

namespace BudgetTracker.IntegrationTests.Platform;

public class PlatformTests(TestHost host)
{
    private readonly HttpClient _client = host.Factory.CreateClient();

    [Fact]
    public async Task Live_is_healthy()
    {
        var response = await _client.GetAsync("/health/live", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Ready_is_healthy_when_the_database_is_reachable()
    {
        var response = await _client.GetAsync("/health/ready", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Unknown_v1_route_returns_problem_json_with_a_stable_code()
    {
        var response = await _client.GetAsync("/v1/nope", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        Assert.Equal("resource.not-found", body.GetProperty("code").GetString());
        Assert.Equal(404, body.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("detail").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("traceId").GetString()));
    }

    [Fact]
    public async Task No_response_sets_a_cookie()
    {
        var response = await _client.GetAsync("/v1/nope", TestContext.Current.CancellationToken);

        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task Cors_allows_the_configured_origin_without_credentials()
    {
        var request = new HttpRequestMessage(HttpMethod.Options, "/v1/nope");
        request.Headers.Add("Origin", ApiFactory.AllowedOrigin);
        request.Headers.Add("Access-Control-Request-Method", "POST");
        request.Headers.Add("Access-Control-Request-Headers", "authorization,idempotency-key");

        var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(ApiFactory.AllowedOrigin, Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
        Assert.False(response.Headers.Contains("Access-Control-Allow-Credentials"));
    }

    [Fact]
    public async Task Cors_rejects_other_origins()
    {
        var request = new HttpRequestMessage(HttpMethod.Options, "/v1/nope");
        request.Headers.Add("Origin", "https://evil.example");
        request.Headers.Add("Access-Control-Request-Method", "POST");

        var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task OpenApi_document_is_served()
    {
        var response = await _client.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var doc = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        Assert.True(doc.TryGetProperty("openapi", out _));

        // The frontend generates its types from this document: every API route is in it, with bearer auth.
        var paths = doc.GetProperty("paths").EnumerateObject().Select(p => p.Name).ToHashSet();
        foreach (var path in new[]
        {
            "/v1/auth/login", "/v1/profile", "/v1/households/{householdId}/people", "/v1/invites/accept",
            "/v1/households/{householdId}/categories/page", "/v1/transactions/{transactionId}",
            "/v1/recurring/occurrences/{occurrenceId}/undo", "/v1/households/{householdId}/reports/period",
            "/v1/households/{householdId}/events",
        })
        {
            Assert.Contains(path, paths);
        }

        Assert.True(doc.GetProperty("components").GetProperty("securitySchemes").TryGetProperty("Bearer", out _));
        var schemas = doc.GetProperty("components").GetProperty("schemas");
        Assert.True(schemas.TryGetProperty("MonthlyRuleDto", out var rule), "The monthly rule union should be a named schema.");
        Assert.Contains("nth-weekday", rule.GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Scalar_reference_page_is_served()
    {
        var response = await _client.GetAsync("/scalar", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
    }
}
