using BudgetTracker.Domain.SharedKernel;
using Xunit;

namespace BudgetTracker.UnitTests.Domain;

public class ResultTests
{
    private static readonly Error Boom = Error.NotFound("thing.not-found", "No such thing.");

    [Fact]
    public void Success_has_no_error()
    {
        var result = Result.Success();

        Assert.True(result.IsSuccess);
        Assert.False(result.IsFailure);
        Assert.Null(result.Error);
    }

    [Fact]
    public void Failure_carries_its_error()
    {
        var result = Result.Failure(Boom);

        Assert.True(result.IsFailure);
        Assert.Equal(Boom, result.Error);
    }

    [Fact]
    public void Typed_success_exposes_its_value()
    {
        Result<int> result = 42;

        Assert.True(result.IsSuccess);
        Assert.Equal(42, result.Value);
    }

    [Fact]
    public void Typed_failure_has_no_value()
    {
        Result<int> result = Boom;

        Assert.True(result.IsFailure);
        Assert.Throws<InvalidOperationException>(() => result.Value);
    }

    [Fact]
    public void Failure_requires_an_error() =>
        Assert.Throws<ArgumentNullException>(() => Result.Failure(null!));
}
