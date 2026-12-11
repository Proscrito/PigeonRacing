using System.Net;
using System.Text;
using System.Text.Json;
using Npgsql;
using Xunit;

namespace PigeonRacing.IntegrationTests;

public class PostEventsTests
{
    private const string Race = """
        {"type":"race","race_id":"race","release_at":"2026-06-01T07:00:00Z",
         "entries":[{"ring":"A","loft_id":"loft-a"},{"ring":"B","loft_id":"loft-b"}],
         "distances_m":{"loft-a":1000.25,"loft-b":900}}
        """;
    private const string Arrival = """
        {"type":"arrival","timer_id":"Timer","seq":50,"race_id":"race","ring":"C","clock":"2000-01-01T00:10:00Z"}
        """;
    private const string PowerOn = """{"type":"power_on","timer_id":"Timer","seq":10,"clock":"2000-01-01T00:00:00Z"}""";
    private const string ClockCheck = """
        {"type":"clock_check","timer_id":"Timer","seq":30,"clock":"2000-01-01T00:05:00Z","true_time":"2026-06-01T07:05:00Z"}
        """;

    [Theory]
    [InlineData("truncated")]
    [InlineData("not-an-object")]
    [InlineData("unknown-type")]
    [InlineData("missing-required-field")]
    [InlineData("non-utc")]
    [InlineData("negative-distance")]
    [Trait("Assumptions", "A21,A22")]
    public async Task PostEvents_MalformedEvent_ReturnsBadRequestWithoutAppending(string @case)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var schema = await TestSchema.CreateAsync(ct);
        await using var app = HealthTests.CreateApplication(schema.ConnectionString);
        using var client = app.CreateClient();
        var body = @case switch
        {
            "truncated" => """{"type":"power_on","timer_id":""",
            "not-an-object" => "[]",
            "unknown-type" => """{"type":"restart"}""",
            "missing-required-field" => """{"type":"power_on","timer_id":"Timer","clock":"2000-01-01T00:00:00Z"}""",
            "non-utc" => PowerOn.Replace("00:00:00Z", "00:00:00+02:00", StringComparison.Ordinal),
            "negative-distance" => Race.Replace("1000.25", "-1000.25", StringComparison.Ordinal),
            _ => throw new ArgumentOutOfRangeException(nameof(@case))
        };

        await AssertPostAsync(client, body, HttpStatusCode.BadRequest, ct);

        await using var db = NpgsqlDataSource.Create(schema.ConnectionString);
        Assert.Equal(0L, await ReadScalarAsync<long>(db, """
            SELECT (SELECT count(*) FROM races) + (SELECT count(*) FROM timer_events) +
                   (SELECT count(*) FROM ring_replacements)
            """, ct));
    }

    [Fact]
    [Trait("Assumptions", "A19,A22,A30")]
    public async Task PostEvents_OutOfOrderFacts_ReturnOkAndPersist()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var schema = await TestSchema.CreateAsync(ct);
        await using var app = HealthTests.CreateApplication(schema.ConnectionString);
        using var client = app.CreateClient();
        await using var db = NpgsqlDataSource.Create(schema.ConnectionString);

        await AssertPostAsync(client, Arrival, HttpStatusCode.OK, ct);
        Assert.Equal("race", await ReadScalarAsync<string>(db, "SELECT convert_from(race_id, 'UTF8') FROM timer_events", ct));
        await AssertPostAsync(client, ClockCheck, HttpStatusCode.OK, ct);
        await AssertPostAsync(client, PowerOn, HttpStatusCode.OK, ct);
        await AssertPostAsync(client, PowerOn.Replace("\"Timer\"", "\"timer\"", StringComparison.Ordinal), HttpStatusCode.OK, ct);
        await AssertPostAsync(client, RingLink("A", "C"), HttpStatusCode.OK, ct);
        await AssertPostAsync(client, Race, HttpStatusCode.OK, ct);

        Assert.Equal(["10:Timer:power_on", "10:timer:power_on", "30:Timer:clock_check", "50:Timer:arrival"],
            await ReadScalarAsync<string[]>(db, """
                SELECT array_agg(seq || ':' || convert_from(timer_id, 'UTF8') || ':' || event_type
                                 ORDER BY seq, timer_id) FROM timer_events
                """, ct));
        Assert.Equal("race", await ReadScalarAsync<string>(db, "SELECT convert_from(race_id, 'UTF8') FROM races", ct));
        Assert.Equal(["A:C"], await ReadReplacementEdgesAsync(db, ct));
    }

    [Fact]
    [Trait("Assumptions", "A18,A21")]
    public async Task PostEvents_EquivalentRetry_ReturnsOkWithoutAppending()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var schema = await TestSchema.CreateAsync(ct);
        await using var app = HealthTests.CreateApplication(schema.ConnectionString);
        using var client = app.CreateClient();
        await AssertPostAsync(client, Race, HttpStatusCode.OK, ct);
        await AssertPostAsync(client, """
            {"distances_m":{"loft-b":900.0,"loft-a":1000.250},"release_at":"2026-06-01T07:00:00+00:00",
             "entries":[{"loft_id":"loft-b","ring":"B"},{"loft_id":"loft-a","ring":"A"}],
             "extra":{"comment":"retry"},"race_id":"race","type":"race"}
            """, HttpStatusCode.OK, ct);
        await AssertPostAsync(client, PowerOn, HttpStatusCode.OK, ct);
        await AssertPostAsync(client, PowerOn, HttpStatusCode.OK, ct);
        await AssertPostAsync(client, RingLink("A", "B"), HttpStatusCode.OK, ct);
        await AssertPostAsync(client, RingLink("A", "B"), HttpStatusCode.OK, ct);

        await using var db = NpgsqlDataSource.Create(schema.ConnectionString);
        var counts = await ReadScalarAsync<long[]>(db, """
            SELECT ARRAY[(SELECT count(*) FROM races), (SELECT count(*) FROM timer_events),
                         (SELECT count(*) FROM ring_replacements)]
            """, ct);
        Assert.Equal([1L, 1L, 1L], counts);
    }

    [Fact]
    [Trait("Assumptions", "A18,A20")]
    public async Task PostEvents_ConflictingIdentity_ReturnsConflictAndPreservesAcceptedFact()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var schema = await TestSchema.CreateAsync(ct);
        await using var app = HealthTests.CreateApplication(schema.ConnectionString);
        using var client = app.CreateClient();
        await AssertPostAsync(client, Race, HttpStatusCode.OK, ct);
        await AssertPostAsync(client, Race.Replace("1000.25", "1000.26", StringComparison.Ordinal), HttpStatusCode.Conflict, ct);
        await AssertPostAsync(client, PowerOn, HttpStatusCode.OK, ct);
        await AssertPostAsync(client, PowerOn.Replace("00:00:00Z", "00:01:00Z", StringComparison.Ordinal), HttpStatusCode.Conflict, ct);
        await AssertPostAsync(client, Arrival.Replace("\"seq\":50", "\"seq\":10", StringComparison.Ordinal), HttpStatusCode.Conflict, ct);

        await using var db = NpgsqlDataSource.Create(schema.ConnectionString);
        Assert.Equal(1000.25m, await ReadScalarAsync<decimal>(db,
            """SELECT (payload -> 'DistancesM' ->> 'loft-a')::numeric FROM races""", ct));
        Assert.Equal("power_on", await ReadScalarAsync<string>(db, "SELECT event_type FROM timer_events", ct));
        Assert.Equal(new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc), await ReadScalarAsync<DateTime>(db,
            """SELECT (payload ->> 'Clock')::timestamptz FROM timer_events""", ct));
    }

    [Fact]
    [Trait("Assumptions", "A20,A21")]
    public async Task PostEvents_MatchingDigestWithDifferentIdentity_ReturnsConflict()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var schema = await TestSchema.CreateAsync(ct);
        await using var app = HealthTests.CreateApplication(schema.ConnectionString);
        using var client = app.CreateClient();
        await using var db = NpgsqlDataSource.Create(schema.ConnectionString);
        await using var witness = db.CreateCommand("""
            INSERT INTO timer_events (timer_key, seq, timer_id, event_type, payload)
            VALUES (sha256(convert_to('Timer', 'UTF8')), 10, convert_to('Other', 'UTF8'), 'power_on',
                    '{"TimerId":"Other","Seq":10,"Clock":"2000-01-01T00:00:00Z"}'::json)
            """);
        await witness.ExecuteNonQueryAsync(ct);

        await AssertPostAsync(client, PowerOn, HttpStatusCode.Conflict, ct);

        Assert.Equal(["Other"], await ReadScalarAsync<string[]>(db,
            "SELECT array_agg(convert_from(timer_id, 'UTF8')) FROM timer_events", ct));
    }

    [Fact]
    [Trait("Assumptions", "A05,A20")]
    public async Task PostEvents_ReplacementEndpointDigestCollision_ReturnsConflict()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var schema = await TestSchema.CreateAsync(ct);
        await using var app = HealthTests.CreateApplication(schema.ConnectionString);
        using var client = app.CreateClient();
        await using var db = NpgsqlDataSource.Create(schema.ConnectionString);
        // Make an independently valid graph link occupy a different ring's unique key.
        await using var witness = db.CreateCommand("""
            INSERT INTO ring_replacements (pair_key, old_key, new_key, old_ring, new_ring)
            VALUES (sha256('fixture'::bytea), sha256('A'::bytea), sha256('Y'::bytea), 'X'::bytea, 'Y'::bytea)
            """);
        await witness.ExecuteNonQueryAsync(ct);

        await AssertPostAsync(client, RingLink("A", "B"), HttpStatusCode.Conflict, ct);

        Assert.Equal(["X:Y"], await ReadReplacementEdgesAsync(db, ct));
    }

    [Fact]
    [Trait("Assumptions", "A02,A05,A20")]
    public async Task PostEvents_InvalidReplacement_ReturnsConflictWithoutAppending()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var schema = await TestSchema.CreateAsync(ct);
        await using var app = HealthTests.CreateApplication(schema.ConnectionString);
        using var client = app.CreateClient();
        await AssertPostAsync(client, RingLink("B", "C"), HttpStatusCode.OK, ct);
        await AssertPostAsync(client, RingLink("A", "B"), HttpStatusCode.OK, ct);
        await AssertPostAsync(client, RingLink("A", "D"), HttpStatusCode.Conflict, ct);
        await AssertPostAsync(client, RingLink("D", "B"), HttpStatusCode.Conflict, ct);
        await AssertPostAsync(client, RingLink("D", "D"), HttpStatusCode.Conflict, ct);
        await AssertPostAsync(client, RingLink("C", "A"), HttpStatusCode.Conflict, ct);

        await using var db = NpgsqlDataSource.Create(schema.ConnectionString);
        Assert.Equal(["A:B", "B:C"], await ReadReplacementEdgesAsync(db, ct));
    }

    [Fact]
    [Trait("Assumptions", "A05,A20")]
    public async Task PostEvents_ConcurrentCycleFormingReplacements_CommitExactlyOneLink()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var schema = await TestSchema.CreateAsync(ct);
        var settings = new NpgsqlConnectionStringBuilder(schema.ConnectionString) { ApplicationName = Guid.NewGuid().ToString("N") };
        await using var app = HealthTests.CreateApplication(settings.ConnectionString);
        using var client = app.CreateClient();
        await using var db = NpgsqlDataSource.Create(schema.ConnectionString);
        await using var gateConnection = await db.OpenConnectionAsync(ct);
        await using var gate = await gateConnection.BeginTransactionAsync(ct);
        // Allow both requests to read facts, but hold their INSERTs until both are waiting in PostgreSQL.
        await using var lockTable = new NpgsqlCommand("LOCK TABLE ring_replacements IN SHARE MODE", gateConnection, gate);
        await lockTable.ExecuteNonQueryAsync(ct);
        var firstTask = PostAsync(client, RingLink("A", "B"), ct);
        var secondTask = PostAsync(client, RingLink("B", "A"), ct);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            await using var observer = await db.OpenConnectionAsync(deadline.Token);
            await using var waiting = new NpgsqlCommand("""
                SELECT count(*) FROM pg_stat_activity
                WHERE application_name = @name AND cardinality(pg_blocking_pids(pid)) > 0
                """, observer);
            waiting.Parameters.AddWithValue("name", settings.ApplicationName);
            while (!firstTask.IsCompleted && !secondTask.IsCompleted &&
                   (long)(await waiting.ExecuteScalarAsync(deadline.Token))! != 2)
            {
                await Task.Yield();
            }

            Assert.False(firstTask.IsCompleted || secondTask.IsCompleted, "Both POSTs must be waiting in PostgreSQL before releasing INSERTs.");
        }
        finally
        {
            await gate.RollbackAsync(CancellationToken.None);
        }

        using var first = await firstTask;
        using var second = await secondTask;
        var firstWon = first.StatusCode == HttpStatusCode.OK;
        Assert.Equal(HttpStatusCode.OK, firstWon ? first.StatusCode : second.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, firstWon ? second.StatusCode : first.StatusCode);
        Assert.Equal([firstWon ? "A:B" : "B:A"], await ReadReplacementEdgesAsync(db, ct));
    }

    private static string RingLink(string oldRing, string newRing) =>
        $$"""{"type":"ring_replaced","old_ring":"{{oldRing}}","new_ring":"{{newRing}}"}""";

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string body, CancellationToken ct)
    {
        using var content = new StringContent(body, Encoding.UTF8, "application/json");
        return await client.PostAsync(new Uri("/events", UriKind.Relative), content, ct);
    }

    private static async Task AssertPostAsync(HttpClient client, string body, HttpStatusCode expected, CancellationToken ct)
    {
        using var response = await PostAsync(client, body, ct);
        Assert.Equal(expected, response.StatusCode);
        if (expected == HttpStatusCode.OK)
        {
            Assert.Empty(await response.Content.ReadAsStringAsync(ct));
        }
        else
        {
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
            using var problem = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            Assert.Equal((int)expected, problem.RootElement.GetProperty("status").GetInt32());
        }
    }

    private static Task<string[]> ReadReplacementEdgesAsync(NpgsqlDataSource db, CancellationToken ct) =>
        ReadScalarAsync<string[]>(db, """
            SELECT array_agg(convert_from(old_ring, 'UTF8') || ':' || convert_from(new_ring, 'UTF8') ORDER BY old_ring)
            FROM ring_replacements
            """, ct);

    private static async Task<T> ReadScalarAsync<T>(NpgsqlDataSource db, string sql, CancellationToken ct)
    {
        await using var command = db.CreateCommand(sql);
        return Assert.IsType<T>(await command.ExecuteScalarAsync(ct));
    }
}
