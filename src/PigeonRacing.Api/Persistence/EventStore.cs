using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Npgsql;
using NpgsqlTypes;
using PigeonRacing.Core.Facts;

namespace PigeonRacing.Api.Persistence;

internal sealed class EventStore(EventDatabase database)
{
    // Unique indexes use SHA-256 keys so unbounded identifiers fit PostgreSQL B-tree limits; full UTF-8 identities
    // are stored beside them. When an append reports an existing key, FindAsync returns the stored fact and the
    // caller compares it exactly, so a digest match with different identity text is a conflict, not a duplicate.
    // Payloads are json (not jsonb) to preserve escaped NUL and the original precision of domain values.
    public async Task<bool> TryAppendAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, EventFact fact, CancellationToken cancellationToken)
    {
        await using var command = CreateIdentityCommand(connection, transaction, fact, insert: true);
        switch (fact)
        {
            case RaceFact race:
                command.Parameters.AddWithValue("race_id", Encode(race.RaceId));
                break;
            case TimerFact timer:
                var raceId = (timer as ArrivalFact)?.RaceId;
                command.Parameters.AddWithValue("timer_id", Encode(timer.TimerId));
                command.Parameters.AddWithValue("event_type", timer switch
                {
                    ArrivalFact => "arrival",
                    PowerOnFact => "power_on",
                    ClockCheckFact => "clock_check",
                    _ => throw new ArgumentOutOfRangeException(nameof(fact))
                });
                command.Parameters.AddWithValue("race_key", NpgsqlDbType.Bytea, raceId is null ? DBNull.Value : Digest(raceId));
                command.Parameters.AddWithValue("race_id", NpgsqlDbType.Bytea, raceId is null ? DBNull.Value : Encode(raceId));
                break;
            case RingReplacedFact replacement:
                command.Parameters.AddWithValue("old_key", Digest(replacement.OldRing));
                command.Parameters.AddWithValue("new_key", Digest(replacement.NewRing));
                command.Parameters.AddWithValue("old_ring", Encode(replacement.OldRing));
                command.Parameters.AddWithValue("new_ring", Encode(replacement.NewRing));
                break;
        }

        if (fact is not RingReplacedFact)
        {
            command.Parameters.AddWithValue("payload", NpgsqlDbType.Json, JsonSerializer.Serialize(fact, fact.GetType()));
        }

        return await command.ExecuteNonQueryAsync(cancellationToken) == 1;
    }

    public async Task<EventFact?> FindAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, EventFact identity, CancellationToken cancellationToken)
    {
        await using var command = CreateIdentityCommand(connection, transaction, identity, insert: false);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        if (identity is RingReplacedFact)
        {
            return ReadReplacement(reader);
        }

        var factType = identity is RaceFact ? typeof(RaceFact) : reader.GetString(1) switch
        {
            "arrival" => typeof(ArrivalFact),
            "power_on" => typeof(PowerOnFact),
            "clock_check" => typeof(ClockCheckFact),
            _ => throw new InvalidDataException("Unknown stored timer event type.")
        };
        return (EventFact?)JsonSerializer.Deserialize(reader.GetString(0), factType)
            ?? throw new InvalidDataException("Stored event payload is null.");
    }

    public async Task<RaceFact?> FindRaceAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, string raceId, CancellationToken cancellationToken)
    {
        await using var command =         new NpgsqlCommand(
                    "SELECT payload FROM races WHERE race_key = @race_key AND race_id = @race_id", connection, transaction);
        command.Parameters.AddWithValue("race_key", Digest(raceId));
                command.Parameters.AddWithValue("race_id", Encode(raceId));
        return await command.ExecuteScalarAsync(cancellationToken) is string payload
            ? JsonSerializer.Deserialize<RaceFact>(payload) ?? throw new InvalidDataException("Stored race payload is null.")
            : null;
    }

    // Complete histories of every timer that recorded an arrival in the race, so clock epochs reconcile fully.
    // Digests only narrow the lookup; full identifiers decide, so a digest collision never crosses races or timers.
    public async Task<IReadOnlyList<TimerFact>> ReadRaceTimerFactsAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, string raceId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT e.payload, e.event_type FROM timer_events AS e
            WHERE EXISTS (
                SELECT 1 FROM timer_events AS a
                WHERE a.race_key = @race_key AND a.race_id = @race_id
                    AND a.timer_key = e.timer_key AND a.timer_id = e.timer_id)
            ORDER BY e.timer_id, e.seq
            """, connection, transaction);
        command.Parameters.AddWithValue("race_key", Digest(raceId));
        command.Parameters.AddWithValue("race_id", Encode(raceId));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var facts = new List<TimerFact>();
        while (await reader.ReadAsync(cancellationToken))
        {
            var factType = reader.GetString(1) switch
            {
                "arrival" => typeof(ArrivalFact),
                "power_on" => typeof(PowerOnFact),
                "clock_check" => typeof(ClockCheckFact),
                _ => throw new InvalidDataException("Unknown stored timer event type.")
            };
            facts.Add((TimerFact?)JsonSerializer.Deserialize(reader.GetString(0), factType)
                ?? throw new InvalidDataException("Stored event payload is null."));
        }

        return facts;
    }

    public async Task LockReplacementsAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, CancellationToken cancellationToken)
    {
        // All replacement writers must take this lock before reading the graph. The bootstrap lock uses key 1.
        await using var command = new NpgsqlCommand("SELECT pg_advisory_xact_lock(183524281, 2)", connection, transaction);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RingReplacedFact>> ReadReplacementsAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT old_ring, new_ring FROM ring_replacements", connection, transaction);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var replacements = new List<RingReplacedFact>();
        while (await reader.ReadAsync(cancellationToken))
        {
            replacements.Add(ReadReplacement(reader));
        }

        return replacements;
    }

    public ValueTask<NpgsqlConnection> OpenConnectionAsync(CancellationToken cancellationToken) =>
        (database.DataSource ?? throw new InvalidOperationException("ConnectionStrings:PigeonRacing is not configured."))
        .OpenConnectionAsync(cancellationToken);

    private static NpgsqlCommand CreateIdentityCommand(
        NpgsqlConnection connection, NpgsqlTransaction transaction, EventFact identity, bool insert)
    {
        var command = identity switch
        {
            RaceFact => new NpgsqlCommand(insert
                ? """
                    INSERT INTO races (race_key, race_id, payload) VALUES (@race_key, @race_id, @payload)
                    ON CONFLICT (race_key) DO NOTHING
                    """
                : "SELECT payload FROM races WHERE race_key = @race_key", connection, transaction),
            TimerFact => new NpgsqlCommand(insert
                ? """
                    INSERT INTO timer_events (timer_key, seq, timer_id, event_type, race_key, race_id, payload)
                    VALUES (@timer_key, @seq, @timer_id, @event_type, @race_key, @race_id, @payload)
                    ON CONFLICT (timer_key, seq) DO NOTHING
                    """
                : "SELECT payload, event_type FROM timer_events WHERE timer_key = @timer_key AND seq = @seq",
                connection, transaction),
            RingReplacedFact => new NpgsqlCommand(insert
                ? """
                    INSERT INTO ring_replacements (pair_key, old_key, new_key, old_ring, new_ring)
                    VALUES (@pair_key, @old_key, @new_key, @old_ring, @new_ring)
                    ON CONFLICT (pair_key) DO NOTHING
                    """
                : "SELECT old_ring, new_ring FROM ring_replacements WHERE pair_key = @pair_key",
                connection, transaction),
            _ => throw new ArgumentOutOfRangeException(nameof(identity))
        };

        switch (identity)
        {
            case RaceFact race:
                command.Parameters.AddWithValue("race_key", Digest(race.RaceId));
                break;
            case TimerFact timer:
                command.Parameters.AddWithValue("timer_key", Digest(timer.TimerId));
                command.Parameters.AddWithValue("seq", timer.Seq);
                break;
            case RingReplacedFact replacement:
                command.Parameters.AddWithValue("pair_key", PairDigest(replacement.OldRing, replacement.NewRing));
                break;
        }

        return command;
    }

    private static byte[] Encode(string value) => Encoding.UTF8.GetBytes(value);

    private static RingReplacedFact ReadReplacement(NpgsqlDataReader reader) =>
        new(Encoding.UTF8.GetString(reader.GetFieldValue<byte[]>(0)),
            Encoding.UTF8.GetString(reader.GetFieldValue<byte[]>(1)));

    private static byte[] Digest(string value) => SHA256.HashData(Encode(value));

    private static byte[] PairDigest(string oldRing, string newRing)
    {
        var oldBytes = Encode(oldRing);
        var newBytes = Encode(newRing);
        var buffer = new byte[8 + oldBytes.Length + newBytes.Length];
        BinaryPrimitives.WriteInt32BigEndian(buffer, oldBytes.Length);
        oldBytes.CopyTo(buffer, 4);
        BinaryPrimitives.WriteInt32BigEndian(buffer.AsSpan(4 + oldBytes.Length), newBytes.Length);
        newBytes.CopyTo(buffer, 8 + oldBytes.Length);
        return SHA256.HashData(buffer);
    }
}
