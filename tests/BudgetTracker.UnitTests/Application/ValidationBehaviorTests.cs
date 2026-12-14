using BudgetTracker.Application.Abstractions.Behaviors;
using BudgetTracker.Domain.SharedKernel;
using FluentValidation;
using Mediator;
using Xunit;

namespace BudgetTracker.UnitTests.Application;

public class ValidationBehaviorTests
{
    private sealed record Rename(string Name) : ICommand<Result<string>>;

    private sealed record Ping : ICommand<Result>;

    private sealed record NotAResult : ICommand<int>;

    private sealed class RenameValidator : AbstractValidator<Rename>
    {
        public RenameValidator() => RuleFor(c => c.Name).NotEmpty().WithMessage("Name is required.");
    }

    private sealed class RejectEverything<T> : AbstractValidator<T>
    {
        public RejectEverything() => RuleFor(_ => 0).Must(_ => false).WithMessage("No.");
    }

    [Fact]
    public async Task Valid_message_reaches_the_handler()
    {
        var behavior = new ValidationBehavior<Rename, Result<string>>([new RenameValidator()]);

        var result = await behavior.Handle(new Rename("rent"), (m, _) => ValueTask.FromResult(Result.Success(m.Name)), CancellationToken.None);

        Assert.Equal("rent", result.Value);
    }

    [Fact]
    public async Task Invalid_message_returns_a_validation_error_and_skips_the_handler()
    {
        var behavior = new ValidationBehavior<Rename, Result<string>>([new RenameValidator()]);
        var handlerRan = false;

        var result = await behavior.Handle(
            new Rename(""),
            (_, _) =>
            {
                handlerRan = true;
                return ValueTask.FromResult(Result.Success("x"));
            },
            CancellationToken.None);

        Assert.False(handlerRan);
        Assert.True(result.IsFailure);
        Assert.Equal(ErrorType.Validation, result.Error.Type);
        Assert.Equal("validation.failed", result.Error.Code);
        // Field names are camelCase, as they are on the wire.
        Assert.Equal("Name is required.", Assert.Single(result.Error.Errors!["name"]));
    }

    [Fact]
    public async Task Works_for_non_generic_results_too()
    {
        var behavior = new ValidationBehavior<Ping, Result>([new RejectEverything<Ping>()]);

        var result = await behavior.Handle(new Ping(), (_, _) => ValueTask.FromResult(Result.Success()), CancellationToken.None);

        Assert.True(result.IsFailure);
    }

    [Fact]
    public async Task Without_validators_the_handler_runs()
    {
        var behavior = new ValidationBehavior<Ping, Result>([]);

        var result = await behavior.Handle(new Ping(), (_, _) => ValueTask.FromResult(Result.Success()), CancellationToken.None);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task A_message_that_does_not_return_a_Result_is_a_programming_error()
    {
        var behavior = new ValidationBehavior<NotAResult, int>([new RejectEverything<NotAResult>()]);

        await Assert.ThrowsAnyAsync<Exception>(async () =>
            await behavior.Handle(new NotAResult(), (_, _) => ValueTask.FromResult(1), CancellationToken.None));
    }
}
