using PigeonRacing.Core.Facts;

namespace PigeonRacing.Core.Clock;

public static class ClockReconciler
{
    /// <summary>Reconciles arrivals from complete accepted timer histories, including events from other races.</summary>
    /// <remarks>
    /// Results are ordered by ordinal timer ID, then by sequence. This does not imply physical order across timers.
    /// </remarks>
    public static IReadOnlyList<ReconciledArrival> Reconcile(IEnumerable<TimerFact> facts)
    {
        ArgumentNullException.ThrowIfNull(facts);

        var results = new List<ReconciledArrival>();
        var timers = facts.Distinct()
            .GroupBy(fact => fact.TimerId, StringComparer.Ordinal)
            .OrderBy(timer => timer.Key, StringComparer.Ordinal);

        foreach (var timer in timers)
        {
            var arrivals = new List<ArrivalFact>();
            long? offsetTicks = 0;
            var hasConflict = false;

            foreach (var fact in timer.OrderBy(fact => fact.Seq))
            {
                switch (fact)
                {
                    case PowerOnFact:
                        AppendEpoch(results, arrivals, offsetTicks, hasConflict);
                        arrivals.Clear();
                        offsetTicks = null;
                        hasConflict = false;
                        break;
                    case ClockCheckFact check:
                        var observedOffset = check.TrueTime.UtcTicks - check.Clock.UtcTicks;
                        offsetTicks ??= observedOffset;
                        hasConflict |= offsetTicks != observedOffset;
                        break;
                    case ArrivalFact arrival:
                        arrivals.Add(arrival);
                        break;
                }
            }

            AppendEpoch(results, arrivals, offsetTicks, hasConflict);
        }

        return results;
    }

    private static void AppendEpoch(
        List<ReconciledArrival> results, List<ArrivalFact> arrivals, long? offsetTicks, bool hasConflict)
    {
        foreach (var arrival in arrivals)
        {
            if (hasConflict)
            {
                results.Add(new ReconciledArrival(arrival, ClockUnresolvedReason.ConflictingOffsets));
                continue;
            }

            if (offsetTicks is not long offset)
            {
                results.Add(new ReconciledArrival(arrival, ClockUnresolvedReason.MissingCheck));
                continue;
            }

            var correctedTicks = arrival.Clock.UtcTicks + offset;
            results.Add(correctedTicks < DateTimeOffset.MinValue.UtcTicks || correctedTicks > DateTimeOffset.MaxValue.UtcTicks
                ? new ReconciledArrival(arrival, ClockUnresolvedReason.CorrectedTimeOutOfRange)
                : new ReconciledArrival(arrival, new DateTimeOffset(correctedTicks, TimeSpan.Zero)));
        }
    }
}
