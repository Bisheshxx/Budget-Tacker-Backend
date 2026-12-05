using BudgetTracker.Application;
using BudgetTracker.Domain.SharedKernel;
using Mediator;
using Xunit;

namespace BudgetTracker.UnitTests.Architecture;

public class CqrsConventionTests
{
    private static readonly System.Reflection.Assembly ApplicationAssembly = typeof(DependencyInjection).Assembly;

    private static IEnumerable<(Type Message, Type Response)> Messages() =>
        ApplicationAssembly.GetTypes()
            .Where(t => t is { IsAbstract: false, IsInterface: false })
            .SelectMany(t => t.GetInterfaces()
                .Where(i => i.IsGenericType && (
                    i.GetGenericTypeDefinition() == typeof(ICommand<>) ||
                    i.GetGenericTypeDefinition() == typeof(IQuery<>)))
                .Select(i => (Message: t, Response: i.GetGenericArguments()[0])));

    [Fact]
    public void Every_command_and_query_returns_a_Result()
    {
        var offenders = Messages()
            .Where(m => m.Response != typeof(Result) &&
                        !(m.Response.IsGenericType && m.Response.GetGenericTypeDefinition() == typeof(Result<>)))
            .Select(m => m.Message.FullName)
            .ToList();

        Assert.Empty(offenders);
    }

    [Fact]
    public void No_command_or_query_carries_a_caller_supplied_user_id()
    {
        string[] forbidden = ["UserId", "ProfileId", "CreatedBy", "ActorId"];

        var offenders = Messages()
            .SelectMany(m => m.Message.GetProperties().Select(p => (m.Message, p.Name)))
            .Where(x => forbidden.Contains(x.Name, StringComparer.OrdinalIgnoreCase))
            .Select(x => $"{x.Message.FullName}.{x.Name}")
            .ToList();

        Assert.Empty(offenders);
    }
}
