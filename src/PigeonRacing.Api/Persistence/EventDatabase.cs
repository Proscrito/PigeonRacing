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
    EventDatabase database, ILogger<InitializeEventSchema> logger) : BackgroundService
{
    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        if (database.DataSource is not { } dataSource)
        {
            return;
        }

        using var initialAttempt = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        initialAttempt.CancelAfter(TimeSpan.FromSeconds(3));
        try
        {
            await InitializeAsync(dataSource, initialAttempt.Token);
            return;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            LogInitialTimeout(logger);
        }
        catch (NpgsqlException exception) when (exception.IsTransient && !cancellationToken.IsCancellationRequested)
        {
            LogRetry(logger, exception, 0);
        }
        catch (NpgsqlException exception) when (!cancellationToken.IsCancellationRequested)
        {
            LogInitializationFailure(logger, exception);
            return;
        }

        await base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (database.DataSource is not { } dataSource)
        {
            return;
        }

        var delay = TimeSpan.FromMilliseconds(250);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await InitializeAsync(dataSource, stoppingToken);
                return;
            }
            catch (NpgsqlException exception) when (exception.IsTransient && !stoppingToken.IsCancellationRequested)
            {
                LogRetry(logger, exception, delay.TotalSeconds);
            }
            catch (NpgsqlException exception) when (!stoppingToken.IsCancellationRequested)
            {
                LogInitializationFailure(logger, exception);
                return;
            }

            await Task.Delay(delay, stoppingToken);
            delay = TimeSpan.FromSeconds(Math.Min(delay.TotalSeconds * 2, 5));
        }
    }

    private static async Task InitializeAsync(NpgsqlDataSource dataSource, CancellationToken cancellationToken)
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
                    race_key bytea PRIMARY KEY,
                    race_id bytea NOT NULL,
                    payload json NOT NULL
                );
                CREATE TABLE IF NOT EXISTS timer_events (
                    timer_key bytea NOT NULL,
                    seq bigint NOT NULL,
                    timer_id bytea NOT NULL,
                    event_type text NOT NULL,
                    race_key bytea,
                    race_id bytea,
                    payload json NOT NULL,
                    PRIMARY KEY (timer_key, seq)
                );
                CREATE INDEX IF NOT EXISTS timer_events_race_key_idx ON timer_events (race_key);
                CREATE TABLE IF NOT EXISTS ring_replacements (
                    pair_key bytea PRIMARY KEY,
                    old_key bytea NOT NULL UNIQUE,
                    new_key bytea NOT NULL UNIQUE,
                    old_ring bytea NOT NULL,
                    new_ring bytea NOT NULL
                );
                """;
        await command.ExecuteNonQueryAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Event schema initialization failed transiently. Retrying in {DelaySeconds} seconds.")]
    private static partial void LogRetry(ILogger logger, Exception exception, double delaySeconds);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Initial schema attempt timed out. Continuing initialization in the background.")]
    private static partial void LogInitialTimeout(ILogger logger);

    [LoggerMessage(Level = LogLevel.Error, Message = "Event schema initialization failed permanently. Repair the schema or database configuration and restart the API.")]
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

        await using (var columns = dataSource.CreateCommand("""
            SELECT race_key, race_id, payload FROM races WHERE false;
            SELECT timer_key, seq, timer_id, event_type, race_key, race_id, payload FROM timer_events WHERE false;
            SELECT pair_key, old_key, new_key, old_ring, new_ring FROM ring_replacements WHERE false;
            """))
        {
            await columns.ExecuteNonQueryAsync(cancellationToken);
        }

        // ON CONFLICT and endpoint uniqueness need these exact unique, valid, non-partial, non-expression indexes.
        await using var indexes = dataSource.CreateCommand("""
            SELECT count(*) FROM (VALUES
                ('races', ARRAY['race_key']),
                ('timer_events', ARRAY['seq', 'timer_key']),
                ('ring_replacements', ARRAY['pair_key']),
                ('ring_replacements', ARRAY['old_key']),
                ('ring_replacements', ARRAY['new_key'])) AS required (table_name, key_columns)
            WHERE NOT EXISTS (
                SELECT 1 FROM pg_index AS i
                WHERE i.indrelid = to_regclass(required.table_name)
                    AND i.indisunique AND i.indisvalid AND i.indpred IS NULL AND i.indexprs IS NULL
                    AND i.indnkeyatts = cardinality(required.key_columns)
                    AND required.key_columns = ARRAY(
                        SELECT a.attname::text
                        FROM unnest(i.indkey::int2[]) WITH ORDINALITY AS k (attnum, position)
                        JOIN pg_attribute AS a ON a.attrelid = i.indrelid AND a.attnum = k.attnum
                        WHERE k.position <= i.indnkeyatts
                        ORDER BY a.attname::text COLLATE "C"))
            """);
        var missing = (long)(await indexes.ExecuteScalarAsync(cancellationToken))!;
        return missing == 0
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("A required natural-identity unique index is missing.");
    }
}
