using BudgetTracker.Api.Http;
using BudgetTracker.Domain.SharedKernel;
using Xunit;

namespace BudgetTracker.UnitTests.Api;

// Every ErrorType must land on the HTTP status the contract promises, and that status on the right DataError.
public class ErrorResultsTests
{
    [Theory]
    [InlineData(ErrorType.Validation, 422, "invalid")]
    [InlineData(ErrorType.Malformed, 400, "invalid")]
    [InlineData(ErrorType.Unauthenticated, 401, "unauthenticated")]
    [InlineData(ErrorType.Forbidden, 403, "forbidden")]
    [InlineData(ErrorType.NotFound, 404, "not-found")]
    [InlineData(ErrorType.Conflict, 409, "conflict")]
    [InlineData(ErrorType.RateLimited, 429, "rate-limited")]
    [InlineData(ErrorType.Unexpected, 500, "unknown")]
    public void ErrorType_maps_to_status_and_DataError(ErrorType type, int status, string dataError)
    {
        var actual = ErrorResults.StatusFor(type);

        Assert.Equal(status, actual);
        Assert.Equal(dataError, DataErrorMap.FromStatus(actual));
    }
}
