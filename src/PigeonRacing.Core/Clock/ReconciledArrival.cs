using PigeonRacing.Core.Facts;

namespace PigeonRacing.Core.Clock;

public enum ClockUnresolvedReason
{
    MissingCheck,
    ConflictingOffsets,
    CorrectedTimeOutOfRange
}

public sealed record ReconciledArrival
{
    internal ReconciledArrival(ArrivalFact arrival, DateTimeOffset correctedUtc)
    {
        Arrival = arrival;
        CorrectedUtc = correctedUtc;
    }

    internal ReconciledArrival(ArrivalFact arrival, ClockUnresolvedReason unresolvedReason)
    {
        Arrival = arrival;
        UnresolvedReason = unresolvedReason;
    }

    public ArrivalFact Arrival { get; }
    public DateTimeOffset? CorrectedUtc { get; }
    public ClockUnresolvedReason? UnresolvedReason { get; }
}
