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

    [Fact]
    public async Task Root_ReturnsIndexOfEndpoints()
    {
        await using var application = CreateApplication("Host=127.0.0.1;Port=1;Timeout=1;Username=unused");
        using var client = application.CreateClient();

        using var response = await client.GetAsync("/", TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("/health/ready", body);
        Assert.Contains("POST /events", body);
        Assert.Contains("/races/{race_id}/results", body);
    }

    internal static WebApplicationFactory<Program> CreateApplication(string connectionString) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["ConnectionStrings:PigeonRacing"] = connectionString })));
}
