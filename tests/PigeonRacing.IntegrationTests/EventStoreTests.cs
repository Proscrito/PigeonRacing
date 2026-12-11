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
        await using var connection = new NpgsqlConnection(schema.ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand("""
            INSERT INTO ring_replacements (old_ring, new_ring)
            VALUES (convert_to('old', 'UTF8'), convert_to('new', 'UTF8'));
            """, connection);
        Assert.Equal(1, await command.ExecuteNonQueryAsync(ct));

        command.CommandText = """
            INSERT INTO ring_replacements (old_ring, new_ring)
            VALUES (convert_to(@old, 'UTF8'), convert_to(@new, 'UTF8'));
            """;
        command.Parameters.AddWithValue("old", oldRing);
        command.Parameters.AddWithValue("new", newRing);
        var exception = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(ct));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, exception.SqlState);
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
