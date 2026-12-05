using System.Reflection;
using BudgetTracker.Domain.SharedKernel;
using FluentValidation;
using Mediator;

namespace BudgetTracker.Application.Abstractions.Behaviors;

/// <summary>
/// Runs every FluentValidation validator for a command or query before its handler. A failure becomes a
/// <c>validation.failed</c> result with per-field messages; the handler never runs. Every command and
/// query returns <see cref="Result"/> or <see cref="Result{T}"/>, which is what makes this possible.
/// </summary>
public sealed class ValidationBehavior<TMessage, TResponse>(IEnumerable<IValidator<TMessage>> validators)
    : IPipelineBehavior<TMessage, TResponse>
    where TMessage : IMessage
{
    public async ValueTask<TResponse> Handle(
        TMessage message,
        MessageHandlerDelegate<TMessage, TResponse> next,
        CancellationToken cancellationToken)
    {
        var failures = new List<FluentValidation.Results.ValidationFailure>();
        foreach (var validator in validators)
        {
            var result = await validator.ValidateAsync(message, cancellationToken);
            failures.AddRange(result.Errors);
        }

        if (failures.Count == 0)
        {
            return await next(message, cancellationToken);
        }

        var fields = failures
            .GroupBy(f => f.PropertyName)
            .ToDictionary(g => g.Key, g => g.Select(f => f.ErrorMessage).Distinct().ToArray());

        var error = Error.Validation("validation.failed", "Some fields are not valid.", fields);
        return FailureFactory<TResponse>.Create(error);
    }

    private static class FailureFactory<T>
    {
        public static readonly Func<Error, T> Create = Build();

        private static Func<Error, T> Build()
        {
            if (typeof(T) == typeof(Result))
            {
                return error => (T)(object)Result.Failure(error);
            }

            if (typeof(T).IsGenericType && typeof(T).GetGenericTypeDefinition() == typeof(Result<>))
            {
                var method = typeof(T).GetMethod(nameof(Result.Failure), BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)!;
                return error => (T)method.Invoke(null, [error])!;
            }

            throw new InvalidOperationException(
                $"{typeof(T).Name} is not a Result. Every command and query must return Result or Result<T>.");
        }
    }
}
