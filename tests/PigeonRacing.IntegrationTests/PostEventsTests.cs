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
    [InlineData("event-batch")]
    [InlineData("unknown-type")]
    [InlineData("missing-required-field")]
    [InlineData("non-utc")]
    [InlineData("negative-distance")]
    [Trait("Assumption", "A21")]
    [Trait("Assumption", "A22")]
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
            "event-batch" => $"[{Arrival},{PowerOn}]",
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
    [Trait("Assumption", "A18")]
    [Trait("Assumption", "A19")]
    [Trait("Assumption", "A22")]
    [Trait("Assumption", "A30")]
    public async Task PostEvents_OutOfOrderFacts_ReturnOkAndPersist()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var schema = await TestSchema.CreateAsync(ct);
        await using var app = HealthTests.CreateApplication(schema.ConnectionString);
        using var client = app.CreateClient();
        await using var db = NpgsqlDataSource.Create(schema.ConnectionString);

        await AssertPostAsync(client, Arrival, HttpStatusCode.OK, ct);
        Assert.Equal(0L, await ReadScalarAsync<long>(db, "SELECT count(*) FROM races", ct));
        Assert.Equal(["race:C"], await ReadScalarAsync<string[]>(db, """
            SELECT array_agg(convert_from(race_id, 'UTF8') || ':' || (payload ->> 'Ring'))
            FROM timer_events WHERE event_type = 'arrival'
            """, ct));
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
    [Trait("Assumption", "A18")]
    [Trait("Assumption", "A21")]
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

    [Theory]
    [InlineData("arrival", 50)]
    [InlineData("clock_check", 30)]
    [Trait("Assumption", "A18")]
    [Trait("Assumption", "A21")]
    public async Task PostEvents_TimerRetryWithEquivalentUtcTimestamps_ReturnsOkWithoutAppending(string eventType, int sequence)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var schema = await TestSchema.CreateAsync(ct);
        await using var app = HealthTests.CreateApplication(schema.ConnectionString);
        using var client = app.CreateClient();
        await using var db = NpgsqlDataSource.Create(schema.ConnectionString);
        var original = eventType == "arrival" ? Arrival : ClockCheck;

        await AssertPostAsync(client, original, HttpStatusCode.OK, ct);
        await AssertPostAsync(client, original.Replace("Z\"", "+00:00\"", StringComparison.Ordinal), HttpStatusCode.OK, ct);

        Assert.Equal([$"Timer:{sequence}:{eventType}"], await ReadTimerIdentitiesAsync(db, ct));
    }

    [Fact]
    [Trait("Assumption", "A18")]
    [Trait("Assumption", "A20")]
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
    [Trait("Assumption", "A20")]
    [Trait("Assumption", "A21")]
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
    [Trait("Assumption", "A20")]
    public async Task PostEvents_RaceDigestCollision_ReturnsConflictAndPreservesAcceptedRace()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var schema = await TestSchema.CreateAsync(ct);
        await using var app = HealthTests.CreateApplication(schema.ConnectionString);
        using var client = app.CreateClient();
        await using var db = NpgsqlDataSource.Create(schema.ConnectionString);
        await using var witness = db.CreateCommand("""
            INSERT INTO races (race_key, race_id, payload)
            VALUES (sha256('race'::bytea), 'other'::bytea,
                    '{"RaceId":"other","ReleaseAt":"2026-06-01T07:00:00Z",
                      "Entries":[{"Ring":"A","LoftId":"loft-a"},{"Ring":"B","LoftId":"loft-b"}],
                      "DistancesM":{"loft-a":1000.25,"loft-b":900}}'::json)
            """);
        Assert.Equal(1, await witness.ExecuteNonQueryAsync(ct));

        await AssertPostAsync(client, Race, HttpStatusCode.Conflict, ct);

        Assert.Equal(["other:other"], await ReadScalarAsync<string[]>(db, """
            SELECT array_agg(convert_from(race_id, 'UTF8') || ':' || (payload ->> 'RaceId')) FROM races
            """, ct));
    }

    [Fact]
    [Trait("Assumption", "A20")]
    public async Task PostEvents_ReplacementPairDigestCollision_ReturnsConflictAndPreservesAcceptedLink()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var schema = await TestSchema.CreateAsync(ct);
        await using var app = HealthTests.CreateApplication(schema.ConnectionString);
        using var client = app.CreateClient();
        await using var db = NpgsqlDataSource.Create(schema.ConnectionString);
        // The pair key belongs to A -> B; neither endpoint key collides with X -> Y.
        await using var witness = db.CreateCommand("""
            INSERT INTO ring_replacements (pair_key, old_key, new_key, old_ring, new_ring)
            VALUES (sha256(int4send(1) || 'A'::bytea || int4send(1) || 'B'::bytea),
                    sha256('X'::bytea), sha256('Y'::bytea), 'X'::bytea, 'Y'::bytea)
            """);
        Assert.Equal(1, await witness.ExecuteNonQueryAsync(ct));

        await AssertPostAsync(client, RingLink("A", "B"), HttpStatusCode.Conflict, ct);

        Assert.Equal(["X:Y"], await ReadReplacementEdgesAsync(db, ct));
    }

    [Fact]
    [Trait("Assumption", "A05")]
    [Trait("Assumption", "A20")]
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
    [Trait("Assumption", "A02")]
    [Trait("Assumption", "A05")]
    [Trait("Assumption", "A20")]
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
    [Trait("Assumption", "A05")]
    [Trait("Assumption", "A20")]
    public async Task PostEvents_ConcurrentCycleFormingReplacements_CommitExactlyOneLink()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var schema = await TestSchema.CreateAsync(ct);
        await using var db = NpgsqlDataSource.Create(schema.ConnectionString);
        var (first, second) = await PostConcurrentlyAsync(schema, db, "LOCK TABLE ring_replacements IN SHARE MODE",
            RingLink("A", "B"), RingLink("B", "A"), ct);

        var firstWon = first == HttpStatusCode.OK;
        Assert.Equal(HttpStatusCode.OK, firstWon ? first : second);
        Assert.Equal(HttpStatusCode.Conflict, firstWon ? second : first);
        Assert.Equal([firstWon ? "A:B" : "B:A"], await ReadReplacementEdgesAsync(db, ct));
    }

    [Fact]
    [Trait("Assumption", "A18")]
    [Trait("Assumption", "A30")]
    public async Task PostEvents_ConcurrentIdenticalArrivals_BothReturnOkAndCommitOneFact()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var schema = await TestSchema.CreateAsync(ct);
        await using var db = NpgsqlDataSource.Create(schema.ConnectionString);
        var (first, second) = await PostConcurrentlyAsync(schema, db, "LOCK TABLE timer_events IN SHARE MODE",
            Arrival, Arrival, ct);

        Assert.Equal(HttpStatusCode.OK, first);
        Assert.Equal(HttpStatusCode.OK, second);
        Assert.Equal(["Timer:50:arrival"], await ReadTimerIdentitiesAsync(db, ct));
    }

    private static async Task<(HttpStatusCode First, HttpStatusCode Second)> PostConcurrentlyAsync(
        TestSchema schema, NpgsqlDataSource db, string gateSql, string firstBody, string secondBody, CancellationToken ct)
    {
        var settings = new NpgsqlConnectionStringBuilder(schema.ConnectionString) { ApplicationName = Guid.NewGuid().ToString("N") };
        await using var app = HealthTests.CreateApplication(settings.ConnectionString);
        using var client = app.CreateClient();
        await using var gateConnection = await db.OpenConnectionAsync(ct);
        await using var gate = await gateConnection.BeginTransactionAsync(ct);
        // Allow both requests to read facts, but hold their INSERTs until both are waiting in PostgreSQL.
        await using var lockTable = new NpgsqlCommand(gateSql, gateConnection, gate);
        await lockTable.ExecuteNonQueryAsync(ct);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(10));
        var firstTask = PostAsync(client, firstBody, deadline.Token);
        var secondTask = PostAsync(client, secondBody, deadline.Token);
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
        return (first.StatusCode, second.StatusCode);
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

    private static Task<string[]> ReadTimerIdentitiesAsync(NpgsqlDataSource db, CancellationToken ct) =>
        ReadScalarAsync<string[]>(db, """
            SELECT array_agg(convert_from(timer_id, 'UTF8') || ':' || seq || ':' || event_type ORDER BY timer_id, seq)
            FROM timer_events
            """, ct);

    private static async Task<T> ReadScalarAsync<T>(NpgsqlDataSource db, string sql, CancellationToken ct)
    {
        await using var command = db.CreateCommand(sql);
        return Assert.IsType<T>(await command.ExecuteScalarAsync(ct));
    }
}
