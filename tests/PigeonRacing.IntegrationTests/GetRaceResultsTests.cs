using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Xunit;

namespace PigeonRacing.IntegrationTests;

public class GetRaceResultsTests
{
    private const string Race = """
        {"type":"race","race_id":"race","release_at":"2026-06-01T07:00:00Z",
         "entries":[{"ring":"A","loft_id":"loft-a"},{"ring":"B","loft_id":"loft-b"}],
         "distances_m":{"loft-a":1000.25,"loft-b":900}}
        """;

    [Fact]
    [Trait("Assumptions", "A24")]
    public async Task GetResults_UnknownRace_ReturnsNotFound()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var schema = await TestSchema.CreateAsync(ct);
        await using var app = HealthTests.CreateApplication(schema.ConnectionString);
        using var client = app.CreateClient();

        using var response = await client.GetAsync("/races/missing/results", ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    [Trait("Assumptions", "A24")]
    public async Task GetResults_RaceWithoutArrivals_ReturnsEmptyArray()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var schema = await TestSchema.CreateAsync(ct);
        await using var app = HealthTests.CreateApplication(schema.ConnectionString);
        using var client = app.CreateClient();
        await PostAsync(client, Race, ct);

        using var response = await client.GetAsync("/races/race/results", ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("[]", await response.Content.ReadAsStringAsync(ct));
    }

    [Fact]
    [Trait("Assumptions", "A17,A23")]
    public async Task GetResults_AcceptedFacts_ReturnsRankedArrayInPublishedShape()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var schema = await TestSchema.CreateAsync(ct);
        await using var app = HealthTests.CreateApplication(schema.ConnectionString);
        using var client = app.CreateClient();
        // Arrivals precede the race and the ring link: results include every completed accepted write.
        await PostAsync(client, Arrival(1, "A", "07:10:00"), ct);
        await PostAsync(client, Arrival(2, "B", "07:05:00"), ct);
        await PostAsync(client, Arrival(3, "other-ring", "07:01:00"), ct);
        await PostAsync(client, Race, ct);

        using var response = await client.GetAsync("/races/race/results", ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var items = document.RootElement.EnumerateArray().ToArray();
        Assert.Equal(["B", "A"], items.Select(i => i.GetProperty("ring").GetString()));
        Assert.Equal([180.00m, 100.03m], items.Select(i => i.GetProperty("speed_m_per_min").GetDecimal()));
        Assert.All(items, i => Assert.Equal(["ring", "speed_m_per_min"],
            i.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal)));
    }

    [Fact]
    [Trait("Assumptions", "A13,A14")]
    public async Task GetResults_LaterAcceptedCalibration_ChangesSubsequentRead()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var schema = await TestSchema.CreateAsync(ct);
        await using var app = HealthTests.CreateApplication(schema.ConnectionString);
        using var client = app.CreateClient();
        await PostAsync(client, Race, ct);
        await PostAsync(client, """{"type":"power_on","timer_id":"T","seq":1,"clock":"2000-01-01T00:00:00Z"}""", ct);
        await PostAsync(client, Arrival(2, "B", "00:05:00", "2000-01-01"), ct);
        Assert.Equal("[]", await GetBodyAsync(client, ct));

        await PostAsync(client, """
            {"type":"clock_check","timer_id":"T","seq":3,"clock":"2000-01-01T00:06:00Z","true_time":"2026-06-01T07:06:00Z"}
            """, ct);

        using var document = JsonDocument.Parse(await GetBodyAsync(client, ct));
        var item = Assert.Single(document.RootElement.EnumerateArray());
        Assert.Equal("B", item.GetProperty("ring").GetString());
        Assert.Equal(180.00m, item.GetProperty("speed_m_per_min").GetDecimal());
    }

    private static string Arrival(int seq, string ring, string time, string date = "2026-06-01") =>
        $$"""{"type":"arrival","timer_id":"T","seq":{{seq}},"race_id":"race","ring":"{{ring}}","clock":"{{date}}T{{time}}Z"}""";

    private static async Task<string> GetBodyAsync(HttpClient client, CancellationToken ct)
    {
        using var response = await client.GetAsync("/races/race/results", ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync(ct);
    }

    private static async Task PostAsync(HttpClient client, string body, CancellationToken ct)
    {
        using var content = new StringContent(body, Encoding.UTF8, "application/json");
        using var response = await client.PostAsync("/events", content, ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
