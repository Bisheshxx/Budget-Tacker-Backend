using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using BudgetTracker.IntegrationTests.Infrastructure;
using Xunit;

namespace BudgetTracker.IntegrationTests.Platform;

public class ControllerTests(TestHost host)
{
    private readonly HttpClient _client = host.Factory.CreateClient();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Controller_routes_are_versioned_and_json_is_camelCase()
    {
        var response = await _client.PostAsJsonAsync("/v1/_test/echo", new { name = "rent", amount = 1200 }, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("rent", body.GetProperty("name").GetString());
        Assert.Equal(1200, body.GetProperty("amount").GetInt32());
    }

    [Fact]
    public async Task Binding_validation_failure_is_a_422_problem_with_field_errors()
    {
        var response = await _client.PostAsJsonAsync("/v1/_test/echo", new { name = "x", amount = 1 }, Ct);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("validation.failed", body.GetProperty("code").GetString());
        Assert.True(body.GetProperty("errors").EnumerateObject().Any());
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("traceId").GetString()));
        Assert.Equal("/v1/_test/echo", body.GetProperty("instance").GetString());
    }

    [Fact]
    public async Task Invalid_json_is_a_400_malformed_problem()
    {
        using var content = new StringContent("{ not json", Encoding.UTF8, "application/json");

        var response = await _client.PostAsync("/v1/_test/echo", content, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("request.malformed", body.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Successful_result_maps_to_200_with_the_value()
    {
        var response = await _client.GetAsync("/v1/_test/result/5", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(5, await response.Content.ReadFromJsonAsync<int>(Ct));
    }

    [Fact]
    public async Task Successful_result_without_a_value_maps_to_204()
    {
        var response = await _client.GetAsync("/v1/_test/no-content", Ct);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Theory]
    [InlineData("validation", 422)]
    [InlineData("malformed", 400)]
    [InlineData("unauthenticated", 401)]
    [InlineData("forbidden", 403)]
    [InlineData("notFound", 404)]
    [InlineData("conflict", 409)]
    [InlineData("rateLimited", 429)]
    public async Task Failed_result_maps_to_its_status_with_the_stable_code(string type, int status)
    {
        var response = await _client.GetAsync($"/v1/_test/fail/{type}", Ct);

        Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("test.failure", body.GetProperty("code").GetString());
        Assert.Equal("That did not work.", body.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Unhandled_exception_is_a_500_that_hides_internals()
    {
        var response = await _client.GetAsync("/v1/_test/boom", Ct);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var raw = await response.Content.ReadAsStringAsync(Ct);
        Assert.DoesNotContain("secret internals", raw, StringComparison.Ordinal);
        Assert.Equal("server.error", JsonDocument.Parse(raw).RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Unknown_v1_routes_still_return_the_not_found_problem()
    {
        var response = await _client.GetAsync("/v1/does-not-exist", Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("resource.not-found", body.GetProperty("code").GetString());
    }
}
