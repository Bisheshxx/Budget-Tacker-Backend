using System.Text.RegularExpressions;
using BudgetTracker.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BudgetTracker.IntegrationTests.Isolation;

/// <summary>
/// Fails when a household-scoped or row-addressed endpoint has no case in <see cref="IsolationMatrix"/>.
/// A route is in scope when it lives under /v1, takes a route parameter, and is not an auth route.
/// Routes without parameters that still read household data are listed in <see cref="AlsoInScope"/>.
/// </summary>
public partial class MatrixCoverageTests(TestHost host)
{
    private static readonly string[] AlsoInScope = ["GET /v1/recurring/occurrences"];

    private List<string> ScopedRoutes()
    {
        var sources = host.Factory.Services.GetRequiredService<EndpointDataSource>();
        return sources.Endpoints
            .OfType<RouteEndpoint>()
            .SelectMany(endpoint =>
            {
                var template = "/" + ParameterConstraint().Replace(endpoint.RoutePattern.RawText!.TrimStart('/'), "{$1}");
                var methods = endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [];
                return methods.Select(method => $"{method} {template}");
            })
            .Where(key => key.Contains(" /v1/", StringComparison.Ordinal)
                && !key.Contains("/v1/auth/", StringComparison.Ordinal)
                && !key.Contains("/v1/_test", StringComparison.Ordinal)
                && !key.Contains("{**", StringComparison.Ordinal)
                && (key.Contains('{', StringComparison.Ordinal) || AlsoInScope.Contains(key)))
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    [Fact]
    public void Every_scoped_endpoint_has_an_isolation_case()
    {
        var covered = IsolationMatrix.Cases.Select(c => c.Key).ToHashSet();

        var missing = ScopedRoutes().Where(route => !covered.Contains(route)).ToList();

        Assert.True(missing.Count == 0, "Add an IsolationMatrix case for: " + string.Join(", ", missing));
    }

    [Fact]
    public void Every_isolation_case_is_a_real_endpoint()
    {
        var routes = ScopedRoutes().ToHashSet();

        var stale = IsolationMatrix.Cases.Select(c => c.Key).Where(key => !routes.Contains(key)).ToList();

        Assert.True(stale.Count == 0, "These IsolationMatrix cases match no endpoint: " + string.Join(", ", stale));
    }

    [Fact]
    public void Scope_detection_sees_the_household_routes() =>
        Assert.Contains("GET /v1/households/{householdId}/people", ScopedRoutes());

    [GeneratedRegex(@"\{(\w+)(:[^}]*)?\}")]
    private static partial Regex ParameterConstraint();
}
