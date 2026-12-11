using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using PigeonRacing.Api.Persistence;
using PigeonRacing.Core.Facts;
using Xunit;

namespace PigeonRacing.IntegrationTests;

public class EventStoreTests
{
    [Fact]
    [Trait("Assumptions", "A18-A21,A30")]
    public async Task Startup_InitializesEmptySchemaAndPreservesCommittedFactsAcrossApiRestart()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var schema = await TestSchema.CreateAsync(ct);
        var clock = new DateTimeOffset(2001, 1, 1, 12, 0, 0, TimeSpan.Zero).AddTicks(1234567);
        const decimal distance = 1234567890.1234567890123456789m;
        var arrival = new ArrivalFact("timer\0A", long.MaxValue, "race\0A", "ring-é", clock);
        var powerOn = new PowerOnFact(arrival.TimerId, 1, clock);
        var check = new ClockCheckFact("timer-a", arrival.Seq, clock, clock.AddTicks(1));
        var replacement = new RingReplacedFact(arrival.Ring, "ring-new");
        var race = new RaceFact(arrival.RaceId, clock, [new RaceEntry(arrival.Ring, "loft\0")],
            new Dictionary<string, decimal> { ["loft\0"] = distance });

        await using (var first = HealthTests.CreateApplication(schema.ConnectionString))
        {
            using var client = first.CreateClient();
            using var ready = await client.GetAsync("/health/ready", ct);
            Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
            var store = first.Services.GetRequiredService<EventStore>();
            await using var connection = await store.OpenConnectionAsync(ct);
            await using var transaction = await connection.BeginTransactionAsync(ct);
            Assert.True(await store.TryAppendAsync(connection, transaction, arrival, ct));
            Assert.True(await store.TryAppendAsync(connection, transaction, powerOn, ct));
            Assert.True(await store.TryAppendAsync(connection, transaction, check, ct));
            Assert.True(await store.TryAppendAsync(connection, transaction, replacement, ct));
            Assert.True(await store.TryAppendAsync(connection, transaction, race, ct));
            Assert.False(await store.TryAppendAsync(connection, transaction, race with { ReleaseAt = clock.AddSeconds(1) }, ct));
            Assert.False(await store.TryAppendAsync(connection, transaction, replacement, ct));
            Assert.False(await store.TryAppendAsync(connection, transaction, new PowerOnFact(arrival.TimerId, arrival.Seq, clock), ct));
            await transaction.CommitAsync(ct);
        }

        await using var restarted = HealthTests.CreateApplication(schema.ConnectionString);
        using var restartedClient = restarted.CreateClient();
        using var restartedReady = await restartedClient.GetAsync("/health/ready", ct);
        Assert.Equal(HttpStatusCode.OK, restartedReady.StatusCode);
        var restartedStore = restarted.Services.GetRequiredService<EventStore>();
        await using var readerConnection = await restartedStore.OpenConnectionAsync(ct);
        await using var readerTransaction = await readerConnection.BeginTransactionAsync(ct);
        var competingIdentity = new PowerOnFact(arrival.TimerId, arrival.Seq, clock);
        Assert.Equal(arrival, await restartedStore.FindAsync(readerConnection, readerTransaction, competingIdentity, ct));
        Assert.Equal(powerOn, await restartedStore.FindAsync(readerConnection, readerTransaction, powerOn, ct));
        Assert.Equal(check, await restartedStore.FindAsync(readerConnection, readerTransaction, check, ct));
        Assert.Equal(replacement, await restartedStore.FindAsync(readerConnection, readerTransaction, replacement, ct));
        var storedRace = Assert.IsType<RaceFact>(await restartedStore.FindAsync(readerConnection, readerTransaction, race, ct));
        Assert.Equal(arrival.RaceId, storedRace.RaceId);
        Assert.Equal(clock, storedRace.ReleaseAt);
        Assert.Equal(new RaceEntry("ring-é", "loft\0"), Assert.Single(storedRace.Entries));
        Assert.Equal(distance, storedRace.DistancesM["loft\0"]);
        Assert.Null(await restartedStore.FindAsync(readerConnection, readerTransaction, race with { RaceId = "missing" }, ct));
        await readerTransaction.CommitAsync(ct);

        await using var count = new NpgsqlCommand("SELECT count(*) FROM timer_events", readerConnection);
        Assert.Equal(3L, await count.ExecuteScalarAsync(ct));
    }

    [Theory]
    [InlineData("old", "another-new")]
    [InlineData("another-old", "new")]
    [Trait("Assumptions", "A20")]
    public async Task RingReplacementTable_RejectsReusedEndpoint(string oldRing, string newRing)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var schema = await TestSchema.CreateAsync(ct);
        await using var application = HealthTests.CreateApplication(schema.ConnectionString);
        using var client = application.CreateClient();
        var store = application.Services.GetRequiredService<EventStore>();
        await using var connection = await store.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        Assert.True(await store.TryAppendAsync(connection, transaction, new RingReplacedFact("old", "new"), ct));

        var exception = await Assert.ThrowsAsync<PostgresException>(() =>
            store.TryAppendAsync(connection, transaction, new RingReplacedFact(oldRing, newRing), ct));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, exception.SqlState);
    }

    [Fact]
    [Trait("Assumptions", "A18,A21")]
    public async Task TenKilobyteIdentifiers_AreStoredInFullAndDeduplicated()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var schema = await TestSchema.CreateAsync(ct);
        await using var application = HealthTests.CreateApplication(schema.ConnectionString);
        using var client = application.CreateClient();
        var random = new Random(20261211);
        string LongId()
        {
            var bytes = new byte[7500];
            random.NextBytes(bytes);
            return Convert.ToBase64String(bytes);
        }

        var raceId = LongId();
        var timerId = LongId();
        var clock = new DateTimeOffset(2001, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var race = new RaceFact(raceId, clock, [new RaceEntry("ring", "loft")],
            new Dictionary<string, decimal> { ["loft"] = 1000m });
        var arrival = new ArrivalFact(timerId, 1, raceId, LongId(), clock);
        var replacement = new RingReplacedFact(LongId(), LongId());
        Assert.Equal(10_000, timerId.Length);

        var store = application.Services.GetRequiredService<EventStore>();
        await using var connection = await store.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        Assert.True(await store.TryAppendAsync(connection, transaction, race, ct));
        Assert.True(await store.TryAppendAsync(connection, transaction, arrival, ct));
        Assert.True(await store.TryAppendAsync(connection, transaction, replacement, ct));
        Assert.False(await store.TryAppendAsync(connection, transaction, race, ct));
        Assert.False(await store.TryAppendAsync(connection, transaction, arrival, ct));
        Assert.False(await store.TryAppendAsync(connection, transaction, replacement, ct));
        await transaction.CommitAsync(ct);

        await using var readTransaction = await connection.BeginTransactionAsync(ct);
        Assert.Equal(raceId, Assert.IsType<RaceFact>(await store.FindAsync(connection, readTransaction, race, ct)).RaceId);
        Assert.Equal(arrival, await store.FindAsync(connection, readTransaction, arrival, ct));
        Assert.Equal(replacement, await store.FindAsync(connection, readTransaction, replacement, ct));
        await using var stored = new NpgsqlCommand(
            "SELECT convert_from(timer_id, 'UTF8') = @timer AND convert_from(race_id, 'UTF8') = @race FROM timer_events",
            connection, readTransaction);
        stored.Parameters.AddWithValue("timer", timerId);
        stored.Parameters.AddWithValue("race", raceId);
        Assert.Equal(true, await stored.ExecuteScalarAsync(ct));
    }

    [Fact]
    [Trait("Assumptions", "A20")]
    public async Task DigestMatchWithDifferentStoredIdentity_IsNotTreatedAsDuplicate()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var schema = await TestSchema.CreateAsync(ct);
        await using var application = HealthTests.CreateApplication(schema.ConnectionString);
        using var client = application.CreateClient();
        var clock = new DateTimeOffset(2001, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var submitted = new PowerOnFact("timer-a", 1, clock);
        var forged = submitted with { TimerId = "timer-forged" };
        await using var connection = new NpgsqlConnection(schema.ConnectionString);
        await connection.OpenAsync(ct);
        await using var insert = new NpgsqlCommand("""
            INSERT INTO timer_events (timer_key, seq, timer_id, event_type, payload)
            VALUES (sha256(convert_to('timer-a', 'UTF8')), 1, convert_to('timer-forged', 'UTF8'), 'power_on', @payload::json)
            """, connection);
        insert.Parameters.AddWithValue("payload", System.Text.Json.JsonSerializer.Serialize(forged));
        await insert.ExecuteNonQueryAsync(ct);

        var store = application.Services.GetRequiredService<EventStore>();
        await using var storeConnection = await store.OpenConnectionAsync(ct);
        await using var transaction = await storeConnection.BeginTransactionAsync(ct);
        Assert.False(await store.TryAppendAsync(storeConnection, transaction, submitted, ct));
        var stored = await store.FindAsync(storeConnection, transaction, submitted, ct);
        Assert.Equal(forged, stored);
        Assert.NotEqual(submitted, stored);
    }

    [Fact]
    public async Task ExistingTableWithoutIdentityConstraint_ReadinessFails()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var schema = await TestSchema.CreateAsync(ct);
        await using (var connection = new NpgsqlConnection(schema.ConnectionString))
        {
            await connection.OpenAsync(ct);
            await using var create = new NpgsqlCommand("""
                CREATE TABLE timer_events (
                    timer_key bytea NOT NULL, seq bigint NOT NULL, timer_id bytea NOT NULL, event_type text NOT NULL,
                    race_key bytea, race_id bytea, payload json NOT NULL)
                """, connection);
            await create.ExecuteNonQueryAsync(ct);
        }

        await using var application = HealthTests.CreateApplication(schema.ConnectionString);
        using var client = application.CreateClient();
        using var ready = await client.GetAsync("/health/ready", ct);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, ready.StatusCode);
    }
    [Fact]
    public async Task RequiredTableUnavailable_ReadinessFailsButLivenessSucceeds()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var schema = await TestSchema.CreateAsync(ct);
        await using var application = HealthTests.CreateApplication(schema.ConnectionString);
        using var client = application.CreateClient();
        using var initial = await client.GetAsync("/health/ready", ct);
        Assert.Equal(HttpStatusCode.OK, initial.StatusCode);

        await using var connection = new NpgsqlConnection(schema.ConnectionString);
        await connection.OpenAsync(ct);
        await using var drop = new NpgsqlCommand("DROP TABLE timer_events", connection);
        await drop.ExecuteNonQueryAsync(ct);

        using var ready = await client.GetAsync("/health/ready", ct);
        using var live = await client.GetAsync("/health/live", ct);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, ready.StatusCode);
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
    }

    private sealed class TestSchema(NpgsqlDataSource admin, string name, string connectionString) : IAsyncDisposable
    {
        public string ConnectionString { get; } = connectionString;

        public static async Task<TestSchema> CreateAsync(CancellationToken cancellationToken)
        {
            var configured = Environment.GetEnvironmentVariable("ConnectionStrings__PigeonRacing");
            Assert.SkipWhen(string.IsNullOrWhiteSpace(configured), "No PostgreSQL integration test connection configured.");
            var name = $"test_{Guid.NewGuid():N}";
            var settings = new NpgsqlConnectionStringBuilder(configured) { SearchPath = name, Pooling = false };
            await using var connection = new NpgsqlConnection(settings.ConnectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = new NpgsqlCommand($"CREATE SCHEMA {name}", connection);
            await command.ExecuteNonQueryAsync(cancellationToken);
            return new TestSchema(NpgsqlDataSource.Create(settings.ConnectionString), name, settings.ConnectionString);
        }

        public async ValueTask DisposeAsync()
        {
            await using var dataSource = admin;
            await using var command = dataSource.CreateCommand($"DROP SCHEMA {name} CASCADE");
            await command.ExecuteNonQueryAsync();
        }
    }
}
