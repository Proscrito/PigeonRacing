using System.Data;
using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;
using Npgsql;
using PigeonRacing.Api.Contracts;
using PigeonRacing.Api.Persistence;
using PigeonRacing.Core.Facts;
using PigeonRacing.Core.Identity;

namespace PigeonRacing.Api.Endpoints;

internal static partial class PostEventsEndpoint
{
    public static async Task<Results<Ok, ProblemHttpResult>> HandleAsync(
        HttpRequest request, EventStore store, ILoggerFactory loggerFactory, CancellationToken cancellationToken)
    {
        var logger = loggerFactory.CreateLogger(typeof(PostEventsEndpoint));
        EventFact fact;
        try
        {
            fact = await EventRequestReader.ReadAsync(request.Body, cancellationToken);
        }
        catch (JsonException exception)
        {
            return Reject(logger, StatusCodes.Status400BadRequest, "Malformed event", exception.Message);
        }

        await using var connection = await store.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        EventFact? accepted = null;
        if (fact is RingReplacedFact replacement)
        {
            await store.LockReplacementsAsync(connection, transaction, cancellationToken);
            accepted = await store.FindAsync(connection, transaction, replacement, cancellationToken);
            if (accepted is null)
            {
                var replacements = await store.ReadReplacementsAsync(connection, transaction, cancellationToken);
                try
                {
                    _ = new BirdIdentityIndex(replacements.Append(replacement));
                }
                catch (ArgumentException exception) when (exception.ParamName == "replacements")
                {
                    return Reject(logger, StatusCodes.Status409Conflict, "Conflicting ring replacement", exception.Message);
                }
            }
        }

        try
        {
            if (accepted is null && !await store.TryAppendAsync(connection, transaction, fact, cancellationToken))
            {
                accepted = await store.FindAsync(connection, transaction, fact, cancellationToken)
                    ?? throw new InvalidDataException("An event identity conflict has no stored fact.");
            }
        }
        catch (PostgresException exception) when (fact is RingReplacedFact &&
            exception.SqlState == PostgresErrorCodes.UniqueViolation &&
            exception.TableName == "ring_replacements" &&
            exception.ConstraintName is "ring_replacements_old_key_key" or "ring_replacements_new_key_key")
        {
            return Reject(logger, StatusCodes.Status409Conflict, "Conflicting ring replacement",
                "A replacement endpoint key is already in use.");
        }

        if (accepted is not null && !IsEquivalent(accepted, fact))
        {
            return Reject(logger, StatusCodes.Status409Conflict, "Conflicting event",
                "The event key is already used by a different fact.");
        }

        await transaction.CommitAsync(cancellationToken);
        return TypedResults.Ok();
    }

    private static bool IsEquivalent(EventFact stored, EventFact submitted) =>
        stored is RaceFact existing && submitted is RaceFact incoming
            ? existing.RaceId == incoming.RaceId
                && existing.ReleaseAt == incoming.ReleaseAt
                && EventRequestReader.OrderRaceEntries(existing.Entries).SequenceEqual(incoming.Entries)
                && existing.DistancesM.Count == incoming.DistancesM.Count
                && existing.DistancesM.All(pair =>
                    incoming.DistancesM.TryGetValue(pair.Key, out var distance) && distance == pair.Value)
            : stored.Equals(submitted);

    private static ProblemHttpResult Reject(ILogger logger, int statusCode, string title, string reason)
    {
        LogRejectedEvent(logger, statusCode, reason);
        return TypedResults.Problem(statusCode: statusCode, title: title);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Event rejected with HTTP {StatusCode}: {Reason}")]
    private static partial void LogRejectedEvent(ILogger logger, int statusCode, string reason);
}
