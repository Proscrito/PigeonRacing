using System.Data;
using Microsoft.AspNetCore.Http.HttpResults;
using PigeonRacing.Api.Contracts;
using PigeonRacing.Api.Persistence;
using PigeonRacing.Core.Results;

namespace PigeonRacing.Api.Endpoints;

internal static class GetRaceResultsEndpoint
{
    public static async Task<Results<Ok<RaceResultDto[]>, NotFound>> HandleAsync(
        string raceId, EventStore store, CancellationToken cancellationToken)
    {
        await using var connection = await store.OpenConnectionAsync(cancellationToken);
        // One repeatable-read snapshot keeps race, timer and replacement facts mutually consistent.
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var race = await store.FindRaceAsync(connection, transaction, raceId, cancellationToken);
        if (race is null)
        {
            return TypedResults.NotFound();
        }

        var timerFacts = await store.ReadRaceTimerFactsAsync(connection, transaction, raceId, cancellationToken);
        var replacements = await store.ReadReplacementsAsync(connection, transaction, cancellationToken);
        var results = RaceResultCalculator.Calculate(race, timerFacts, replacements);
        return TypedResults.Ok(results.Select(r => new RaceResultDto(r.Ring, r.SpeedMPerMin)).ToArray());
    }
}
