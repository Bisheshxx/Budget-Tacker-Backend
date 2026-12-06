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
            .GroupBy(f => ToCamelCase(f.PropertyName))
            .ToDictionary(g => g.Key, g => g.Select(f => f.ErrorMessage).Distinct().ToArray());

        // A rule may carry a registry code (e.g. auth.invalid-email); otherwise the generic one.
        var specific = failures.FirstOrDefault(f => f.ErrorCode?.Contains('.', StringComparison.Ordinal) == true);
        var error = specific is null
            ? Error.Validation("validation.failed", "Some fields are not valid.", fields)
            : Error.Validation(specific.ErrorCode, specific.ErrorMessage, fields);
        return ResultFactory<TResponse>.Failure(error);
    }

    // Field names match the camelCase JSON the client sent ("AmountCents" -> "amountCents", "Rule.Day" -> "rule.day").
    private static string ToCamelCase(string path) =>
        string.Join('.', path.Split('.').Select(part => part.Length == 0 ? part : char.ToLowerInvariant(part[0]) + part[1..]));
}
