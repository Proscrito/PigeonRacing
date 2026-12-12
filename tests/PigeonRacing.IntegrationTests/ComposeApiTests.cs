using System.Net;
using System.Text;
using System.Text.Json;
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

    [Theory]
    [InlineData("clock-epochs")]
    [InlineData("reverse-calibration")]
    [InlineData("ring-history")]
    [InlineData("uncertain-arrivals")]
    [InlineData("season-day")]
    [Trait("Assumption", "A22")]
    [Trait("Assumption", "A23")]
    public async Task GoldenScenario_OnComposeApi_MatchesIndependentExpectedResults(string scenario)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = CreateClient();
        await WaitForReadinessAsync(client, cancellationToken);

        var scenarioDirectory = Path.Combine(AppContext.BaseDirectory, "scenarios", scenario);
        var eventsJson = await File.ReadAllTextAsync(Path.Combine(scenarioDirectory, "events.json"), cancellationToken);
        using var events = JsonDocument.Parse(eventsJson);
        Assert.Equal(JsonValueKind.Array, events.RootElement.ValueKind);
        foreach (var eventElement in events.RootElement.EnumerateArray())
        {
            await PostEventAsync(client, eventElement.GetRawText(), cancellationToken);
        }

        using var response = await client.GetAsync($"/races/{scenario}/results", cancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var actualJson = await response.Content.ReadAsStringAsync(cancellationToken);
        var expectedJson = await File.ReadAllTextAsync(Path.Combine(scenarioDirectory, "expected.json"), cancellationToken);

        Assert.Equal(ReadResults(expectedJson), ReadResults(actualJson));
    }

    [Fact]
    [Trait("Assumption", "A24")]
    public async Task Results_OnComposeApi_DistinguishUnknownRaceFromKnownEmptyRace()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = CreateClient();
        await WaitForReadinessAsync(client, cancellationToken);

        using (var unknown = await client.GetAsync($"/races/unknown-{Guid.NewGuid():N}/results", cancellationToken))
        {
            Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        }

        var raceId = $"empty-{Guid.NewGuid():N}";
        await PostEventAsync(client, $$$"""
            {"type":"race","race_id":"{{{raceId}}}","release_at":"2026-06-01T07:00:00Z",
             "entries":[{"ring":"empty-ring","loft_id":"empty-loft"}],"distances_m":{"empty-loft":1000}}
            """, cancellationToken);

        using var empty = await client.GetAsync($"/races/{raceId}/results", cancellationToken);
        Assert.Equal(HttpStatusCode.OK, empty.StatusCode);
        Assert.Equal("[]", await empty.Content.ReadAsStringAsync(cancellationToken));
    }

    [Fact]
    [Trait("Assumption", "A22")]
    [Trait("Assumption", "A23")]
    [Trait("Assumption", "A30")]
    public async Task Results_OnComposeApi_ImmediatelyIncludeAcceptedWrite()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = CreateClient();
        await WaitForReadinessAsync(client, cancellationToken);

        var suffix = Guid.NewGuid().ToString("N");
        var raceId = $"read-after-write-{suffix}";
        var ring = $"RAW-{suffix}";
        await PostEventAsync(client, $$$"""
            {"type":"race","race_id":"{{{raceId}}}","release_at":"2026-06-01T07:00:00Z",
             "entries":[{"ring":"{{{ring}}}","loft_id":"raw-loft"}],"distances_m":{"raw-loft":1000}}
            """, cancellationToken);
        await PostEventAsync(client, $$$"""
            {"type":"arrival","timer_id":"raw-timer-{{{suffix}}}","seq":1,"race_id":"{{{raceId}}}",
             "ring":"{{{ring}}}","clock":"2026-06-01T07:05:00Z"}
            """, cancellationToken);

        using var response = await client.GetAsync($"/races/{raceId}/results", cancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var actual = ReadResults(await response.Content.ReadAsStringAsync(cancellationToken));

        Assert.Equal([new ScenarioResult(ring, 200m)], actual);
    }

    private static HttpClient CreateClient()
    {
        var baseUrl = Environment.GetEnvironmentVariable("PIGEONRACING_API_URL");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(baseUrl), "PIGEONRACING_API_URL is not set; no external API to test.");
        return new HttpClient { BaseAddress = new Uri(baseUrl!), Timeout = TimeSpan.FromSeconds(5) };
    }

    private static async Task PostEventAsync(HttpClient client, string body, CancellationToken cancellationToken)
    {
        using var content = new StringContent(body, Encoding.UTF8, "application/json");
        using var response = await client.PostAsync("/events", content, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static ScenarioResult[] ReadResults(string json)
    {
        using var document = JsonDocument.Parse(json);
        Assert.Equal(JsonValueKind.Array, document.RootElement.ValueKind);
        return document.RootElement.EnumerateArray().Select(item =>
        {
            Assert.Equal(JsonValueKind.Object, item.ValueKind);
            Assert.Equal(["ring", "speed_m_per_min"],
                item.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));

            var ring = item.GetProperty("ring");
            var speed = item.GetProperty("speed_m_per_min");
            Assert.Equal(JsonValueKind.String, ring.ValueKind);
            Assert.Equal(JsonValueKind.Number, speed.ValueKind);
            return new ScenarioResult(ring.GetString()!, speed.GetDecimal());
        }).ToArray();
    }

    private sealed record ScenarioResult(string Ring, decimal SpeedMPerMin);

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
