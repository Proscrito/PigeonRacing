using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace PigeonRacing.IntegrationTests;

public class HealthTests
{
    [Fact]
    public async Task DatabaseUnavailable_ReadinessFailsButLivenessSucceeds()
    {
        await using var application = CreateApplication("Host=127.0.0.1;Port=1;Timeout=1;Username=unused");
        using var client = application.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        using var ready = await client.GetAsync("/health/ready", cancellationToken);
        using var live = await client.GetAsync("/health/live", cancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, ready.StatusCode);
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
    }

    internal static WebApplicationFactory<Program> CreateApplication(string connectionString) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["ConnectionStrings:PigeonRacing"] = connectionString })));
}
