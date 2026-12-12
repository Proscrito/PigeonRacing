using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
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

    [Fact]
    [Trait("Assumptions", "A22,A24")]
    public async Task GetResults_RaceIdWithEncodedSlashOrPercent_ResolvesExactIdentifier()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var schema = await TestSchema.CreateAsync(ct);
        await using var app = HealthTests.CreateApplication(schema.ConnectionString).WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddTransient<IStartupFilter, KestrelPathFilter>()));
        using var client = app.CreateClient();
        await PostAsync(client, Race.Replace("\"race_id\":\"race\"", "\"race_id\":\"a/b\"", StringComparison.Ordinal), ct);
        await PostAsync(client, Race.Replace("\"race_id\":\"race\"", "\"race_id\":\"a%2Fb\"", StringComparison.Ordinal), ct);
        await PostAsync(client, Arrival(1, "A", "07:10:00").Replace("\"race\"", "\"a/b\"", StringComparison.Ordinal), ct);

        Assert.Equal(["A"], await GetRingsAsync(client, "a%2Fb", ct));
        Assert.Empty(await GetRingsAsync(client, "a%252Fb", ct));
        Assert.Equal(["A"], await GetRingsAsync(client, "a%2Fb", ct, "/Results/"));
        Assert.Equal(["A"], await GetRingsAsync(client, "a%2Fb", ct, "/r%65sults", "/r%61ces/"));
        Assert.Equal(["A"], await GetRingsAsync(client, "a%2Fb", ct, "/%52esults/", "/%52aces/"));
    }

    [Fact]
    [Trait("Assumptions", "A14,A23")]
    public async Task GetResults_FactCommittedDuringRead_IsExcludedFromThatReadAndIncludedNext()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var schema = await TestSchema.CreateAsync(ct);
        await using var app = HealthTests.CreateApplication(schema.ConnectionString);
        using var client = app.CreateClient();
        await using var db = NpgsqlDataSource.Create(schema.ConnectionString);
        await PostAsync(client, Race, ct);
        await PostAsync(client, Arrival(1, "B", "07:05:00"), ct);
        await PostAsync(client, Arrival(2, "C", "07:10:00"), ct);

        // Holding the timer table lock pauses the GET after its snapshot starts and before it reads replacements.
        await using var gate = await db.OpenConnectionAsync(ct);
        await using var gateTransaction = await gate.BeginTransactionAsync(ct);
        await using (var lockCommand = new NpgsqlCommand("LOCK TABLE timer_events IN ACCESS EXCLUSIVE MODE", gate, gateTransaction))
        {
            await lockCommand.ExecuteNonQueryAsync(ct);
        }

        using var bounded = CancellationTokenSource.CreateLinkedTokenSource(ct);
        bounded.CancelAfter(TimeSpan.FromSeconds(30));
        var inFlight = GetRingsAsync(client, "race", bounded.Token);
        await WaitUntilBlockedOnLockAsync(db, bounded.Token);
        await PostAsync(client, """{"type":"ring_replaced","old_ring":"A","new_ring":"C"}""", bounded.Token);
        await gateTransaction.RollbackAsync(ct);

        Assert.Equal(["B"], await inFlight);
        Assert.Equal(["B", "A"], await GetRingsAsync(client, "race", ct));
    }

    [Fact]
    [Trait("Assumptions", "A20,A24")]
    public async Task GetResults_MatchingDigestsWithDifferentIdentities_AreNeverReturnedOrIncluded()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var schema = await TestSchema.CreateAsync(ct);
        await using var app = HealthTests.CreateApplication(schema.ConnectionString);
        using var client = app.CreateClient();
        await using var db = NpgsqlDataSource.Create(schema.ConnectionString);
        // Witnesses carry another full identity under this race's / timer's digest.
        await using (var raceWitness = db.CreateCommand("""
            INSERT INTO races (race_key, race_id, payload)
            VALUES (sha256(convert_to('ghost', 'UTF8')), convert_to('other', 'UTF8'),
                    '{"RaceId":"other","ReleaseAt":"2026-06-01T07:00:00+00:00","Entries":[],"DistancesM":{}}'::json)
            """))
        {
            await raceWitness.ExecuteNonQueryAsync(ct);
        }

        using (var missing = await client.GetAsync("/races/ghost/results", ct))
        {
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        }

        await PostAsync(client, Race, ct);
        await PostAsync(client, """{"type":"power_on","timer_id":"T","seq":1,"clock":"2000-01-01T00:00:00Z"}""", ct);
        await PostAsync(client, Arrival(2, "B", "00:05:00", "2000-01-01"), ct);
        await PostAsync(client, """
            {"type":"clock_check","timer_id":"T","seq":4,"clock":"2000-01-01T00:06:00Z","true_time":"2026-06-01T07:06:00Z"}
            """, ct);
        // Under T's digest but a different stored timer id, this conflicting check must not join T's history.
        await using (var timerWitness = db.CreateCommand("""
            INSERT INTO timer_events (timer_key, seq, timer_id, event_type, race_key, race_id, payload)
            VALUES (sha256(convert_to('T', 'UTF8')), 3, convert_to('Other', 'UTF8'), 'clock_check',
                    sha256(convert_to('race', 'UTF8')), convert_to('other', 'UTF8'),
                    '{"TimerId":"T","Seq":3,"Clock":"2000-01-01T00:05:00+00:00","TrueTime":"2026-06-01T07:10:00+00:00"}'::json)
            """))
        {
            await timerWitness.ExecuteNonQueryAsync(ct);
        }

        Assert.Equal(["B"], await GetRingsAsync(client, "race", ct));
    }

    private static async Task WaitUntilBlockedOnLockAsync(NpgsqlDataSource db, CancellationToken ct)
    {
        await using var probe = db.CreateCommand("""
            SELECT count(*) FROM pg_stat_activity
            WHERE wait_event_type = 'Lock' AND query LIKE '%FROM timer_events%' AND pid <> pg_backend_pid()
            """);
        while ((long)(await probe.ExecuteScalarAsync(ct))! == 0)
        {
            await Task.Delay(10, ct);
        }
    }

    private static async Task<string[]> GetRingsAsync(
        HttpClient client, string raceId, CancellationToken ct, string suffix = "/results", string prefix = "/races/")
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{prefix}{raceId}{suffix}");
        request.Headers.Add(KestrelPathFilter.RawTargetHeader, request.RequestUri!.OriginalString);
        using var response = await client.SendAsync(request, ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        return [.. document.RootElement.EnumerateArray().Select(i => i.GetProperty("ring").GetString()!)];
    }

    // TestServer decodes the whole path; this emulates Kestrel, which sets RawTarget and leaves %2F encoded in Path.
    private sealed class KestrelPathFilter : IStartupFilter
    {
        public const string RawTargetHeader = "X-Test-Raw-Target";

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                if (context.Request.Headers.TryGetValue(RawTargetHeader, out var raw))
                {
                    context.Features.GetRequiredFeature<IHttpRequestFeature>().RawTarget = raw.ToString();
                    const string slash = "\u0001";
                    context.Request.Path = new PathString(Uri.UnescapeDataString(
                        raw.ToString().Replace("%2F", slash, StringComparison.OrdinalIgnoreCase)).Replace(slash, "%2F", StringComparison.Ordinal));
                }

                return nextMiddleware(context);
            });
            next(app);
        };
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
