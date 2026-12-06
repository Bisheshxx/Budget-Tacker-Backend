using System.Reflection;
using BudgetTracker.Domain.SharedKernel;

namespace BudgetTracker.Application.Abstractions.Behaviors;

/// <summary>Builds a failed <see cref="Result"/> or <see cref="Result{T}"/> for a pipeline behavior's TResponse.</summary>
internal static class ResultFactory<T>
{
    private static readonly Func<Error, T> Create = Build();

    public static T Failure(Error error) => Create(error);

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
