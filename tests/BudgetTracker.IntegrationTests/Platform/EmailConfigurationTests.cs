using BudgetTracker.IntegrationTests.Infrastructure;
using Microsoft.Extensions.Options;
using Xunit;

namespace BudgetTracker.IntegrationTests.Platform;

public sealed class EmailConfigurationTests(TestHost host)
{
    [Fact]
    public async Task Choosing_smtp_without_its_settings_stops_the_api_at_startup()
    {
        await using var factory = host.CreateFactory(new Dictionary<string, string> { ["Email:Sender"] = "smtp" });

        var failure = Assert.ThrowsAny<OptionsValidationException>(() => factory.CreateClient());

        Assert.Contains("Email:Smtp:Username", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Smtp_with_its_settings_starts()
    {
        await using var factory = host.CreateFactory(new Dictionary<string, string>
        {
            ["Email:Sender"] = "smtp",
            ["Email:Smtp:Username"] = "sender@example.test",
            ["Email:Smtp:Password"] = "app-password",
            ["Email:FromAddress"] = "sender@example.test",
        });

        var response = await factory.CreateClient().GetAsync("/health/live", TestContext.Current.CancellationToken);

        Assert.True(response.IsSuccessStatusCode);
    }
}
