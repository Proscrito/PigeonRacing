namespace PigeonRacing.Core.Facts;

public abstract record EventFact;

public sealed record RaceFact(
    string RaceId,
    DateTimeOffset ReleaseAt,
    IReadOnlyList<RaceEntry> Entries,
    IReadOnlyDictionary<string, decimal> DistancesM) : EventFact;

public sealed record RaceEntry(string Ring, string LoftId);

public abstract record TimerFact(string TimerId, long Seq, DateTimeOffset Clock) : EventFact;

public sealed record ArrivalFact(string TimerId, long Seq, string RaceId, string Ring, DateTimeOffset Clock)
    : TimerFact(TimerId, Seq, Clock);

public sealed record PowerOnFact(string TimerId, long Seq, DateTimeOffset Clock)
    : TimerFact(TimerId, Seq, Clock);

public sealed record ClockCheckFact(string TimerId, long Seq, DateTimeOffset Clock, DateTimeOffset TrueTime)
    : TimerFact(TimerId, Seq, Clock);

public sealed record RingReplacedFact(string OldRing, string NewRing) : EventFact;
