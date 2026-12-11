using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace PigeonRacing.Api.Persistence;

internal sealed class EventDatabase(IConfiguration configuration) : IDisposable
{
    internal NpgsqlDataSource? DataSource { get; } =
        configuration.GetConnectionString("PigeonRacing") is { } connectionString &&
        !string.IsNullOrWhiteSpace(connectionString)
            ? NpgsqlDataSource.Create(connectionString)
            : null;

    public void Dispose() => DataSource?.Dispose();
}

internal sealed partial class InitializeEventSchema(
    EventDatabase database, ILogger<InitializeEventSchema> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (database.DataSource is not { } dataSource)
        {
            return;
        }

        try
        {
            await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            // Serialize bootstrap across API instances; PostgreSQL releases this lock on commit or rollback.
            command.CommandText = "SELECT pg_advisory_xact_lock(183524281, 1)";
            await command.ExecuteNonQueryAsync(cancellationToken);
            command.CommandText = """
                CREATE TABLE IF NOT EXISTS races (
                    race_id bytea PRIMARY KEY,
                    payload json NOT NULL
                );
                CREATE TABLE IF NOT EXISTS timer_events (
                    timer_id bytea NOT NULL,
                    seq bigint NOT NULL,
                    event_type text NOT NULL,
                    race_id bytea,
                    payload json NOT NULL,
                    PRIMARY KEY (timer_id, seq)
                );
                CREATE INDEX IF NOT EXISTS timer_events_race_id_idx ON timer_events (race_id);
                CREATE TABLE IF NOT EXISTS ring_replacements (
                    old_ring bytea NOT NULL UNIQUE,
                    new_ring bytea NOT NULL UNIQUE,
                    PRIMARY KEY (old_ring, new_ring)
                );
                """;
            await command.ExecuteNonQueryAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (NpgsqlException exception) when (!cancellationToken.IsCancellationRequested)
        {
            LogInitializationFailure(logger, exception);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Error, Message = "Event schema initialization failed. Restart the API after repairing database access.")]
    private static partial void LogInitializationFailure(ILogger logger, Exception exception);
}

internal sealed class EventSchemaHealthCheck(EventDatabase database) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        if (database.DataSource is not { } dataSource)
        {
            return HealthCheckResult.Unhealthy("ConnectionStrings:PigeonRacing is not configured.");
        }

        await using var command = dataSource.CreateCommand("""
            SELECT race_id, payload FROM races WHERE false;
            SELECT timer_id, seq, event_type, race_id, payload FROM timer_events WHERE false;
            SELECT old_ring, new_ring FROM ring_replacements WHERE false;
            """);
        await command.ExecuteNonQueryAsync(cancellationToken);
        return HealthCheckResult.Healthy();
    }
}
