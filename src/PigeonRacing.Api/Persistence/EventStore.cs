using System.Text;
using System.Text.Json;
using Npgsql;
using NpgsqlTypes;
using PigeonRacing.Core.Facts;

namespace PigeonRacing.Api.Persistence;

internal sealed class EventStore(EventDatabase database)
{
    // Store UTF-8 identity bytes for ordinal equality, including characters PostgreSQL text cannot hold.
    // Keep payloads as json (not jsonb) to preserve escaped NUL and the original precision of domain values.
    public async Task<bool> TryAppendAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, EventFact fact, CancellationToken cancellationToken)
    {
        await using var command = CreateIdentityCommand(connection, transaction, fact, insert: true);
        switch (fact)
        {
            case ArrivalFact arrival:
                command.Parameters.AddWithValue("race_id", EncodeId(arrival.RaceId));
                break;
            case TimerFact:
                command.Parameters.AddWithValue("race_id", NpgsqlDbType.Bytea, DBNull.Value);
                break;
        }

        if (fact is TimerFact)
        {
            command.Parameters.AddWithValue("event_type", fact switch
            {
                ArrivalFact => "arrival",
                PowerOnFact => "power_on",
                ClockCheckFact => "clock_check",
                _ => throw new ArgumentOutOfRangeException(nameof(fact))
            });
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
            return new RingReplacedFact(
                Encoding.UTF8.GetString(reader.GetFieldValue<byte[]>(0)),
                Encoding.UTF8.GetString(reader.GetFieldValue<byte[]>(1)));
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

    public ValueTask<NpgsqlConnection> OpenConnectionAsync(CancellationToken cancellationToken) =>
        (database.DataSource ?? throw new InvalidOperationException("ConnectionStrings:PigeonRacing is not configured."))
        .OpenConnectionAsync(cancellationToken);

    private static NpgsqlCommand CreateIdentityCommand(
        NpgsqlConnection connection, NpgsqlTransaction transaction, EventFact identity, bool insert)
    {
        var command = identity switch
        {
            RaceFact => new NpgsqlCommand(insert
                ? "INSERT INTO races (race_id, payload) VALUES (@race_id, @payload) ON CONFLICT (race_id) DO NOTHING"
                : "SELECT payload FROM races WHERE race_id = @race_id", connection, transaction),
            TimerFact => new NpgsqlCommand(insert
                ? """
                    INSERT INTO timer_events (timer_id, seq, event_type, race_id, payload)
                    VALUES (@timer_id, @seq, @event_type, @race_id, @payload) ON CONFLICT (timer_id, seq) DO NOTHING
                    """
                : "SELECT payload, event_type FROM timer_events WHERE timer_id = @timer_id AND seq = @seq",
                connection, transaction),
            RingReplacedFact => new NpgsqlCommand(insert
                ? """
                    INSERT INTO ring_replacements (old_ring, new_ring) VALUES (@old_ring, @new_ring)
                    ON CONFLICT (old_ring, new_ring) DO NOTHING
                    """
                : "SELECT old_ring, new_ring FROM ring_replacements WHERE old_ring = @old_ring AND new_ring = @new_ring",
                connection, transaction),
            _ => throw new ArgumentOutOfRangeException(nameof(identity))
        };

        switch (identity)
        {
            case RaceFact race:
                command.Parameters.AddWithValue("race_id", EncodeId(race.RaceId));
                break;
            case TimerFact timer:
                command.Parameters.AddWithValue("timer_id", EncodeId(timer.TimerId));
                command.Parameters.AddWithValue("seq", timer.Seq);
                break;
            case RingReplacedFact replacement:
                command.Parameters.AddWithValue("old_ring", EncodeId(replacement.OldRing));
                command.Parameters.AddWithValue("new_ring", EncodeId(replacement.NewRing));
                break;
        }

        return command;
    }

    private static byte[] EncodeId(string value) => Encoding.UTF8.GetBytes(value);
}
