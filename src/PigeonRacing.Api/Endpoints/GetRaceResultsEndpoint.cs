using System.Data;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.HttpResults;
using PigeonRacing.Api.Contracts;
using PigeonRacing.Api.Persistence;
using PigeonRacing.Core.Facts;
using PigeonRacing.Core.Results;

namespace PigeonRacing.Api.Endpoints;

internal static class GetRaceResultsEndpoint
{
    public static async Task<Results<Ok<RaceResultDto[]>, NotFound>> HandleAsync(
        string raceId, HttpContext context, EventStore store, CancellationToken cancellationToken)
    {
        raceId = DecodeRaceId(context.Features.Get<IHttpRequestFeature>()?.RawTarget, raceId);
        RaceFact? race;
        IReadOnlyList<TimerFact> timerFacts = [];
        IReadOnlyList<RingReplacedFact> replacements = [];
        await using (var connection = await store.OpenConnectionAsync(cancellationToken))
        {
            // One repeatable-read snapshot keeps race, timer and replacement facts mutually consistent.
            await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
            race = await store.FindRaceAsync(connection, transaction, raceId, cancellationToken);
            if (race is not null)
            {
                timerFacts = await store.ReadRaceTimerFactsAsync(connection, transaction, raceId, cancellationToken);
                replacements = await store.ReadReplacementsAsync(connection, transaction, cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }

        if (race is null)
        {
            return TypedResults.NotFound();
        }

        // The connection is already released, so CPU-bound reconciliation does not hold database resources.
        var results = RaceResultCalculator.Calculate(race, timerFacts, replacements);
        return TypedResults.Ok(results.Select(r => new RaceResultDto(r.Ring, r.SpeedMPerMin)).ToArray());
    }

    // Kestrel keeps an encoded slash (%2F) undecoded in the path, so the route value is not the exact identifier.
    // Decode the original path segment exactly once, preserving literal percent sequences.
    private static string DecodeRaceId(string? rawTarget, string routeValue)
    {
        if (string.IsNullOrEmpty(rawTarget))
        {
            return routeValue;
        }

        var query = rawTarget.IndexOf('?', StringComparison.Ordinal);
        var segments = (query < 0 ? rawTarget : rawTarget[..query]).TrimEnd('/').Split('/');
        return segments is ["", var races, var segment, var results]
            && Uri.UnescapeDataString(races).Equals("races", StringComparison.OrdinalIgnoreCase)
            && Uri.UnescapeDataString(results).Equals("results", StringComparison.OrdinalIgnoreCase)
            ? Uri.UnescapeDataString(segment) : routeValue;
    }
}
