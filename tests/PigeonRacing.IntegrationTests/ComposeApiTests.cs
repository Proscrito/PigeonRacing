using System.Net;
using Xunit;

namespace PigeonRacing.IntegrationTests;

// Runs against the Compose-hosted API (compose.test.yaml sets PIGEONRACING_API_URL); skipped otherwise.
public class ComposeApiTests
{
    private static readonly TimeSpan ReadinessTimeout = TimeSpan.FromSeconds(60);

    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task HealthEndpoint_OnComposeApi_ReturnsOk(string path)
    {
        var baseUrl = Environment.GetEnvironmentVariable("PIGEONRACING_API_URL");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(baseUrl), "PIGEONRACING_API_URL is not set; no external API to test.");
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = new HttpClient { BaseAddress = new Uri(baseUrl), Timeout = TimeSpan.FromSeconds(5) };
        await WaitForReadinessAsync(client, cancellationToken);

        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync(cancellationToken));
    }

    private static async Task WaitForReadinessAsync(HttpClient client, CancellationToken cancellationToken)
    {
        var deadline = DateTime.UtcNow + ReadinessTimeout;
        while (true)
        {
            try
            {
                using var response = await client.GetAsync(new Uri("/health/ready", UriKind.Relative), cancellationToken);
                if (response.IsSuccessStatusCode)
                {
                    return;
                }
            }
            catch (Exception ex) when ((ex is HttpRequestException or TaskCanceledException)
                && !cancellationToken.IsCancellationRequested && DateTime.UtcNow < deadline)
            {
            }

            Assert.True(DateTime.UtcNow < deadline, $"API was not ready within {ReadinessTimeout.TotalSeconds} s.");
            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
        }
    }
}
