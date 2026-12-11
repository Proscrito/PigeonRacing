using PigeonRacing.Core.Facts;

namespace PigeonRacing.Core.Clock;

public static class ClockReconciler
{
    /// <summary>Reconciles arrivals from complete accepted timer histories, including events from other races.</summary>
    /// <remarks>
    /// Results are ordered by ordinal timer ID, then by sequence. This does not imply physical order across timers.
    /// </remarks>
    public static IReadOnlyList<ReconciledArrival> Reconcile(IEnumerable<TimerFact> facts) =>
        Reconcile(facts, null);

    internal static IReadOnlyList<ReconciledArrival> Reconcile(
        IEnumerable<TimerFact> facts, ICollection<(TimerFact Fact, DateTimeOffset CorrectedUtc)>? observations)
    {
        ArgumentNullException.ThrowIfNull(facts);

        var results = new List<ReconciledArrival>();
        var timers = facts.Distinct()
            .GroupBy(fact => fact.TimerId, StringComparer.Ordinal)
            .OrderBy(timer => timer.Key, StringComparer.Ordinal);

        foreach (var timer in timers)
        {
            var epoch = new List<TimerFact>();
            long? offsetTicks = 0;
            var hasConflict = false;

            foreach (var fact in timer.OrderBy(fact => fact.Seq))
            {
                switch (fact)
                {
                    case PowerOnFact:
                        AppendEpoch(results, observations, epoch, offsetTicks, hasConflict);
                        epoch.Clear();
                        offsetTicks = null;
                        hasConflict = false;
                        break;
                    case ClockCheckFact check:
                        var observedOffset = check.TrueTime.UtcTicks - check.Clock.UtcTicks;
                        offsetTicks ??= observedOffset;
                        hasConflict |= offsetTicks != observedOffset;
                        break;
                }

                epoch.Add(fact);
            }

            AppendEpoch(results, observations, epoch, offsetTicks, hasConflict);
        }

        return results;
    }

    private static void AppendEpoch(
        List<ReconciledArrival> results,
        ICollection<(TimerFact Fact, DateTimeOffset CorrectedUtc)>? observations,
        List<TimerFact> epoch, long? offsetTicks, bool hasConflict)
    {
        foreach (var fact in epoch)
        {
            if (hasConflict)
            {
                if (fact is ArrivalFact arrival)
                {
                    results.Add(new ReconciledArrival(arrival, ClockUnresolvedReason.ConflictingOffsets));
                }

                continue;
            }

            if (offsetTicks is not long offset)
            {
                if (fact is ArrivalFact arrival)
                {
                    results.Add(new ReconciledArrival(arrival, ClockUnresolvedReason.MissingCheck));
                }

                continue;
            }

            var correctedTicks = fact.Clock.UtcTicks + offset;
            DateTimeOffset? correctedUtc =
                correctedTicks < DateTimeOffset.MinValue.UtcTicks || correctedTicks > DateTimeOffset.MaxValue.UtcTicks
                    ? null : new DateTimeOffset(correctedTicks, TimeSpan.Zero);
            if (correctedUtc is { } time)
            {
                observations?.Add((fact, time));
            }

            if (fact is ArrivalFact resolvedArrival)
            {
                results.Add(correctedUtc is { } arrivalTime
                    ? new ReconciledArrival(resolvedArrival, arrivalTime)
                    : new ReconciledArrival(resolvedArrival, ClockUnresolvedReason.CorrectedTimeOutOfRange));
            }
        }
    }
}
