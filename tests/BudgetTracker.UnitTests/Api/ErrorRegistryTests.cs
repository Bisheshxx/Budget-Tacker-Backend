using System.Reflection;
using System.Text.RegularExpressions;
using BudgetTracker.Api.Http;
using BudgetTracker.Application.Auth;
using BudgetTracker.Application.OAuth;
using BudgetTracker.Domain.Recurring;
using BudgetTracker.Domain.SharedKernel;
using Xunit;

namespace BudgetTracker.UnitTests.Api;

/// <summary>
/// Every error the code can return is in the registry (docs/endpoints.md section 11) under the HTTP status it maps
/// to, so the frontend's <c>DataError</c> mapping never meets an unknown code. Additions to the registry are fine;
/// a code in the code but not in the registry, or under the wrong status, fails here.
/// </summary>
public partial class ErrorRegistryTests
{
    private static readonly Assembly[] Sources =
    [
        typeof(Error).Assembly,
        typeof(BudgetTracker.Application.DependencyInjection).Assembly,
        typeof(Program).Assembly,
    ];

    /// <summary>Errors built by factory methods (they carry arguments), plus the generic ones built in the pipeline.</summary>
    private static IEnumerable<Error> Built() =>
    [
        AuthErrors.LockedOut(60),
        AuthErrors.WeakPassword(["Too short."]),
        RecurringErrors.Invalid("field", "Message."),
        OAuthErrors.InvalidRequest("x"),
        OAuthErrors.InvalidClientMetadata("x"),
        OAuthErrors.InvalidRedirectUriMetadata("x"),
        Error.Malformed(ProblemCodes.Malformed, "x"),
        Error.Validation(ProblemCodes.ValidationFailed, "x"),
        Error.Unauthenticated(ProblemCodes.Unauthenticated, "x"),
        Error.NotFound(ProblemCodes.NotFound, "x"),
        Error.Unexpected(ProblemCodes.ServerError, "x"),
    ];

    private static IEnumerable<Error> Declared() =>
        Sources
            .SelectMany(a => a.GetTypes())
            .SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly))
            .Where(p => p.PropertyType == typeof(Error) && p.GetIndexParameters().Length == 0)
            .Select(p => (Error)p.GetValue(null)!);

    private static Dictionary<string, int> Registry()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "docs", "endpoints.md")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        var text = File.ReadAllText(Path.Combine(dir.FullName, "docs", "endpoints.md"));
        var section = text[text.IndexOf("## 11.", StringComparison.Ordinal)..];
        section = section[..section.IndexOf("\n## ", 5, StringComparison.Ordinal)];

        var registry = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (Match row in RegistryRow().Matches(section))
        {
            var status = row.Groups["status"].Value == "5xx" ? 500 : int.Parse(row.Groups["status"].Value, System.Globalization.CultureInfo.InvariantCulture);
            foreach (Match code in Code().Matches(row.Groups["codes"].Value))
            {
                registry[code.Groups[1].Value] = status;
            }
        }

        return registry;
    }

    [Fact]
    public void The_registry_parses() => Assert.True(Registry().Count > 40);

    [Fact]
    public void Every_error_code_is_registered_under_its_status()
    {
        var registry = Registry();
        var errors = Declared().Concat(Built()).DistinctBy(e => (e.Code, e.Type)).ToList();
        Assert.True(errors.Count > 40, "Error discovery found too few errors; is reflection still seeing them?");

        var problems = errors
            .Select(e => (e.Code, Status: ErrorResults.StatusFor(e.Type)))
            .Where(e => !registry.TryGetValue(e.Code, out var registered) || registered != e.Status)
            .Select(e => registry.TryGetValue(e.Code, out var registered)
                ? $"{e.Code} returns {e.Status} but is registered under {registered}"
                : $"{e.Code} ({e.Status}) is missing from the registry")
            .ToList();

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [GeneratedRegex(@"^\| (?<status>\d{3}|5xx) \| [^|]+ \| (?<codes>[^\n]+) \|$", RegexOptions.Multiline)]
    private static partial Regex RegistryRow();

    [GeneratedRegex("`([a-z-]+\\.[a-z-]+)`")]
    private static partial Regex Code();
}
