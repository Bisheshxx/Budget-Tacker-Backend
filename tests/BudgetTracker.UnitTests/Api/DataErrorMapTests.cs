using BudgetTracker.Api.Http;
using Xunit;

namespace BudgetTracker.UnitTests.Api;

// The status -> DataError table from the backend handoff (section 2, rule 5).
public class DataErrorMapTests
{
    [Theory]
    [InlineData(400, "invalid")]
    [InlineData(422, "invalid")]
    [InlineData(401, "unauthenticated")]
    [InlineData(403, "forbidden")]
    [InlineData(404, "not-found")]
    [InlineData(409, "conflict")]
    [InlineData(429, "rate-limited")]
    [InlineData(500, "unknown")]
    [InlineData(503, "unknown")]
    public void Maps_status_to_the_frontend_DataError_code(int status, string expected) =>
        Assert.Equal(expected, DataErrorMap.FromStatus(status));

    [Theory]
    [InlineData(401, "auth.unauthenticated")]
    [InlineData(404, "resource.not-found")]
    [InlineData(422, "validation.failed")]
    [InlineData(429, "rate-limit.exceeded")]
    [InlineData(500, "server.error")]
    public void Framework_produced_responses_get_a_stable_default_code(int status, string expected) =>
        Assert.Equal(expected, ProblemCodes.DefaultForStatus(status));
}
