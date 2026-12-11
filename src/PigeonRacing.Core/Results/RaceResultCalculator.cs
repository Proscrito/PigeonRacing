using System.Numerics;
using PigeonRacing.Core.Clock;
using PigeonRacing.Core.Facts;
using PigeonRacing.Core.Identity;

namespace PigeonRacing.Core.Results;

public sealed record RaceResult(string Ring, decimal SpeedMPerMin);

public static class RaceResultCalculator
{
    private const int DistanceScale = 28;
    private static readonly BigInteger SpeedRoundingDivisor = BigInteger.Pow(10, DistanceScale - 2);

    /// <summary>Calculates provisional results for a race from a single accepted-fact snapshot.</summary>
    /// <param name="race">The accepted race definition.</param>
    /// <param name="timerFacts">Complete accepted histories of relevant timers, including other-race observations.</param>
    /// <param name="replacements">All accepted ring replacements in the snapshot.</param>
    /// <exception cref="OverflowException">A rounded speed cannot be represented as a decimal.</exception>
    public static IReadOnlyList<RaceResult> Calculate(
        RaceFact race, IEnumerable<TimerFact> timerFacts, IEnumerable<RingReplacedFact> replacements)
    {
        ArgumentNullException.ThrowIfNull(race);

        var identity = new BirdIdentityIndex(replacements);
        var entries = identity.IndexEntries(race);
        var observations = new List<(TimerFact Fact, DateTimeOffset CorrectedUtc)>();
        var arrivals = ClockReconciler.Reconcile(timerFacts, observations);
        var nonQualifyingThrough = new Dictionary<string, long>(StringComparer.Ordinal);
        // Per timer, sequence-ordered observations with the latest corrected time seen so far.
        var observationsByTimer = new Dictionary<string, List<(long Seq, DateTimeOffset LatestTime)>>(StringComparer.Ordinal);
        foreach (var (fact, time) in observations)
        {
            if (!observationsByTimer.TryGetValue(fact.TimerId, out var timerObservations))
            {
                observationsByTimer.Add(fact.TimerId, timerObservations = []);
            }

            var latest = timerObservations.Count > 0 && timerObservations[^1].LatestTime > time
                ? timerObservations[^1].LatestTime : time;
            timerObservations.Add((fact.Seq, latest));
            if (time <= race.ReleaseAt)
            {
                // Only consistent epochs supply evidence; observations are ordered by timer and sequence.
                nonQualifyingThrough[fact.TimerId] = fact.Seq;
            }
        }

        var speeds = new List<(string Ring, BigInteger Numerator, long ElapsedTicks)>();
        var raceArrivals = arrivals.Where(a => StringComparer.Ordinal.Equals(a.Arrival.RaceId, race.RaceId))
            .GroupBy(a => identity.ResolveRing(a.Arrival.Ring), StringComparer.Ordinal);
        foreach (var bird in raceArrivals)
        {
            if (!entries.TryGetValue(bird.Key, out var entry))
            {
                continue;
            }

            var earliest = bird.Min(a => a.CorrectedUtc > race.ReleaseAt ? a.CorrectedUtc : null);
            if (earliest is null)
            {
                continue;
            }

            if (bird.Any(a => a.CorrectedUtc is null
                && !IsBeforeBound(a.Arrival, nonQualifyingThrough)
                && !IsAfterObservationAtOrAfter(a.Arrival, earliest.Value, observationsByTimer)))
            {
                continue;
            }

            var elapsedTicks = earliest.Value.UtcTicks - race.ReleaseAt.UtcTicks;
            speeds.Add((entry.Ring, SpeedNumerator(race.DistancesM[entry.LoftId]), elapsedTicks));
        }

        speeds.Sort((left, right) =>
        {
            var bySpeed = (right.Numerator * left.ElapsedTicks).CompareTo(left.Numerator * right.ElapsedTicks);
            return bySpeed != 0 ? bySpeed : StringComparer.Ordinal.Compare(left.Ring, right.Ring);
        });

        return speeds.Select(speed => new RaceResult(speed.Ring, RoundSpeed(speed.Numerator, speed.ElapsedTicks)))
            .ToArray();
    }

    private static bool IsBeforeBound(ArrivalFact arrival, Dictionary<string, long> bounds) =>
        bounds.TryGetValue(arrival.TimerId, out var seq) && arrival.Seq < seq;

    // True when an earlier same-timer observation was at or after the selected arrival time.
    private static bool IsAfterObservationAtOrAfter(
        ArrivalFact arrival, DateTimeOffset selected,
        Dictionary<string, List<(long Seq, DateTimeOffset LatestTime)>> observationsByTimer)
    {
        if (!observationsByTimer.TryGetValue(arrival.TimerId, out var timerObservations))
        {
            return false;
        }

        var low = 0;
        var high = timerObservations.Count;
        while (low < high)
        {
            var middle = low + ((high - low) / 2);
            if (timerObservations[middle].Seq < arrival.Seq)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low > 0 && timerObservations[low - 1].LatestTime >= selected;
    }

    private static BigInteger SpeedNumerator(decimal distance)
    {
        Span<int> bits = stackalloc int[4];
        decimal.GetBits(distance, bits);
        var coefficient = ((BigInteger)(uint)bits[2] << 64) | ((BigInteger)(uint)bits[1] << 32) | (uint)bits[0];
        var scale = (bits[3] >> 16) & 0xFF;
        // Keep the decimal distance and elapsed ticks exact until after ranking and midpoint rounding.
        return coefficient * BigInteger.Pow(10, DistanceScale - scale) * TimeSpan.TicksPerMinute;
    }

    private static decimal RoundSpeed(BigInteger numerator, long elapsedTicks)
    {
        var divisor = elapsedTicks * SpeedRoundingDivisor;
        var cents = BigInteger.DivRem(numerator, divisor, out var remainder);
        if (remainder * 2 >= divisor)
        {
            cents++;
        }

        var scale = 100m;
        while (scale > 1m && cents % 10 == 0)
        {
            cents /= 10;
            scale /= 10m;
        }

        return (decimal)cents / scale;
    }
}
