using System.Text.Json;
using BudgetTracker.IntegrationTests.Infrastructure;
using Xunit;

namespace BudgetTracker.IntegrationTests.Platform;

public sealed class LoggingTests(TestHost host)
{
    [Fact]
    public async Task Requests_are_logged_to_a_json_file_with_the_path_but_never_the_query_string()
    {
        var folder = Path.Combine(Path.GetTempPath(), "budget-tracker-logs-" + Guid.NewGuid().ToString("N"));
        try
        {
            await using (var factory = host.CreateFactory(new Dictionary<string, string>
            {
                ["LogFiles:Enabled"] = "true",
                ["LogFiles:Path"] = Path.Combine(folder, "api-.log"),
                ["Serilog:MinimumLevel:Default"] = "Information",
            }))
            {
                await factory.CreateClient().GetAsync("/v1/auth/google/callback?code=secret-one-time-code&state=abc", TestContext.Current.CancellationToken);
                await factory.CreateClient().GetAsync("/v1/categories?token=secret-token", TestContext.Current.CancellationToken);
            }

            var file = Assert.Single(Directory.GetFiles(folder, "api-*.log"));
            var text = await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken);
            Assert.DoesNotContain("secret-one-time-code", text, StringComparison.Ordinal);
            Assert.DoesNotContain("secret-token", text, StringComparison.Ordinal);

            var paths = text.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(line => JsonDocument.Parse(line).RootElement)
                .Where(e => e.TryGetProperty("RequestPath", out _))
                .Select(e => e.GetProperty("RequestPath").GetString())
                .ToList();
            Assert.Contains("/v1/auth/google/callback", paths);
            Assert.Contains("/v1/categories", paths);
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }
}
