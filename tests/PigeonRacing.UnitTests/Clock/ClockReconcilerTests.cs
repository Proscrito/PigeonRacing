using PigeonRacing.Core.Clock;
using PigeonRacing.Core.Facts;
using Xunit;

namespace PigeonRacing.UnitTests.Clock;

public class ClockReconcilerTests
{
    [Fact]
    [Trait("Assumption", "A07")]
    [Trait("Assumption", "A09")]
    [Trait("Assumption", "A10")]
    [Trait("Assumption", "A11")]
    [Trait("Assumption", "A14")]
    public void Reconcile_LateResetAndChecks_RebuildsSeparateEpochsAcrossRaces()
    {
        const string timer = "CE-clock";
        var beforeCheck = new ArrivalFact(timer, 5, "clock-epochs", "CE-A", Utc(2, 8, 10));
        var firstReset = new PowerOnFact(timer, 2, Utc(2, 8, 0));
        var firstCheck = new ClockCheckFact(timer, 7, Utc(2, 8, 16), Utc(2, 8, 11));
        var afterCheck = new ArrivalFact(timer, 8, "clock-epochs", "CE-B", Utc(2, 8, 25));
        var secondReset = new PowerOnFact(timer, 10, DateTimeOffset.UnixEpoch);
        var secondEpoch = new ArrivalFact(timer, 13, "clock-epochs", "CE-C", DateTimeOffset.UnixEpoch.AddMinutes(5));
        var otherRace = new ArrivalFact(timer, 20, "clock-epochs-later", "CE-C", DateTimeOffset.UnixEpoch.AddMinutes(20));
        var secondCheck = new ClockCheckFact(timer, 24, DateTimeOffset.UnixEpoch.AddMinutes(30), Utc(2, 9, 10));

        Resolved(Assert.Single(ClockReconciler.Reconcile([beforeCheck])), beforeCheck, Utc(2, 8, 10));
        Unresolved(Assert.Single(ClockReconciler.Reconcile([beforeCheck, firstReset])), beforeCheck,
            ClockUnresolvedReason.MissingCheck);

        TimerFact[] uncalibrated = [beforeCheck, firstReset, firstCheck, afterCheck, secondReset, secondEpoch, otherRace];
        Assert.Collection(ClockReconciler.Reconcile(uncalibrated),
            result => Resolved(result, beforeCheck, Utc(2, 8, 5)),
            result => Resolved(result, afterCheck, Utc(2, 8, 20)),
            result => Unresolved(result, secondEpoch, ClockUnresolvedReason.MissingCheck),
            result => Unresolved(result, otherRace, ClockUnresolvedReason.MissingCheck));
        Assert.Collection(ClockReconciler.Reconcile([.. uncalibrated, secondCheck]),
            result => Resolved(result, beforeCheck, Utc(2, 8, 5)),
            result => Resolved(result, afterCheck, Utc(2, 8, 20)),
            result => Resolved(result, secondEpoch, Utc(2, 8, 45)),
            result => Resolved(result, otherRace, Utc(2, 9, 0)));
    }

    [Theory]
    [InlineData(0, 1, 2)]
    [InlineData(0, 2, 1)]
    [InlineData(1, 0, 2)]
    [InlineData(1, 2, 0)]
    [InlineData(2, 0, 1)]
    [InlineData(2, 1, 0)]
    [Trait("Assumption", "A08")]
    [Trait("Assumption", "A10")]
    public void Reconcile_PermutedHistoriesAndRetry_ResolvesTheSameArrivals(int first, int second, int third)
    {
        const string timer = "RC-clock";
        var reset = new PowerOnFact(timer, 10, DateTimeOffset.UnixEpoch);
        var arrival = new ArrivalFact(timer, 15, "reverse-calibration", "RC-1", DateTimeOffset.UnixEpoch.AddMinutes(5));
        var check = new ClockCheckFact(timer, 21, DateTimeOffset.UnixEpoch.AddMinutes(20), Utc(1, 8, 30));
        var otherTimer = new ArrivalFact("rc-clock", 15, arrival.RaceId, "Other", Utc(1, 8, 12));
        var retry = arrival with { };
        TimerFact[] history = [reset, arrival, check];

        Assert.Collection(ClockReconciler.Reconcile([otherTimer, history[first], history[second], retry, history[third]]),
            result => Resolved(result, arrival, Utc(1, 8, 15)),
            result => Resolved(result, otherTimer, Utc(1, 8, 12)));
    }

    [Fact]
    [Trait("Assumption", "A12")]
    [Trait("Assumption", "A13")]
    public void Reconcile_ConflictingChecks_PreservesUnresolvedArrivalWithoutPoisoningTheNextEpoch()
    {
        const string timer = "UA-south";
        var epoch = DateTimeOffset.UnixEpoch;
        var firstReset = new PowerOnFact(timer, 1, epoch);
        var uncertain = new ArrivalFact(timer, 2, "uncertain-arrivals", "UA-earlier", epoch.AddMinutes(3));
        var check = new ClockCheckFact(timer, 3, epoch.AddMinutes(6), Utc(3, 8, 6));
        var contradiction = new ClockCheckFact(timer, 4, epoch.AddMinutes(7), Utc(3, 8, 8));
        var agreesWithFirst = new ClockCheckFact(timer, 5, epoch.AddMinutes(8), Utc(3, 8, 8));
        var nextReset = new PowerOnFact(timer, 6, epoch);
        var later = new ArrivalFact(timer, 7, uncertain.RaceId, uncertain.Ring, epoch.AddMinutes(5));
        var nextCheck = new ClockCheckFact(timer, 8, epoch.AddMinutes(10), Utc(3, 8, 20));
        TimerFact[] consistent = [firstReset, uncertain, check, agreesWithFirst, nextReset, later, nextCheck];

        Assert.Collection(ClockReconciler.Reconcile(consistent),
            result => Resolved(result, uncertain, Utc(3, 8, 3)),
            result => Resolved(result, later, Utc(3, 8, 15)));

        TimerFact[] inconsistent = [firstReset, uncertain, check, contradiction, agreesWithFirst, nextReset, later, nextCheck];
        foreach (var facts in new[] { inconsistent, inconsistent.Reverse().ToArray() })
        {
            Assert.Collection(ClockReconciler.Reconcile(facts),
                result => Unresolved(result, uncertain, ClockUnresolvedReason.ConflictingOffsets),
                result => Resolved(result, later, Utc(3, 8, 15)));
        }
    }

    [Fact]
    [Trait("Assumption", "A07")]
    [Trait("Assumption", "A12")]
    public void Reconcile_InitialCheckContradictsZero_LeavesArrivalUnresolved()
    {
        const string timer = "UA-north";
        var arrival = new ArrivalFact(timer, 1, "uncertain-arrivals", "UA-initial-conflict", Utc(3, 8, 12));
        var contradictsZero = new ClockCheckFact(timer, 2, Utc(3, 8, 13), Utc(3, 8, 14));

        Unresolved(Assert.Single(ClockReconciler.Reconcile([contradictsZero, arrival])), arrival,
            ClockUnresolvedReason.ConflictingOffsets);
    }

    [Fact]
    [Trait("Assumption", "A10")]
    public void Reconcile_FractionalCalibrationAndSeasonMidpoint_PreservesExactTicks()
    {
        var epoch = DateTimeOffset.UnixEpoch;
        var release = Utc(6, 8, 0).AddTicks(2_500_000);
        var midpoint = new ArrivalFact("SD-ridge-clock", 8, "season-day", "SD-mid",
            Utc(6, 8, 10).AddTicks(308_500_000));
        var reset = new PowerOnFact("SD-south-clock", 20, epoch);
        var afterReset = new ArrivalFact(reset.TimerId, 23, "season-day", "SD-new",
            epoch.AddMinutes(5).AddTicks(2_500_001));
        var check = new ClockCheckFact(reset.TimerId, 24, epoch.AddMinutes(20).AddTicks(2_500_002),
            Utc(6, 8, 30).AddTicks(2_500_003));
        var expectedArrival = Utc(6, 8, 15).AddTicks(2_500_002);

        Assert.Collection(ClockReconciler.Reconcile([check, afterReset, midpoint, reset]),
            result =>
            {
                var corrected = Assert.IsType<DateTimeOffset>(result.CorrectedUtc);
                Assert.Equal(midpoint, result.Arrival);
                Assert.Equal(6_306_000_000L, (corrected - release).Ticks);
            },
            result => Resolved(result, afterReset, expectedArrival));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Assumption", "A11")]
    public void Reconcile_CorrectionOutsideUtcRange_LeavesOnlyThatArrivalUnresolved(bool upperBound)
    {
        const string timer = "range-clock";
        var boundary = upperBound ? DateTimeOffset.MaxValue : DateTimeOffset.MinValue;
        var inward = upperBound ? -1 : 1;
        var adjacent = boundary.AddTicks(inward);
        var reset = new PowerOnFact(timer, 1, adjacent);
        var outside = new ArrivalFact(timer, 2, "race", "Outside", boundary);
        var inside = new ArrivalFact(timer, 3, "race", "Inside", adjacent);
        var check = new ClockCheckFact(timer, 4, adjacent, boundary);

        Assert.Collection(ClockReconciler.Reconcile([reset, outside, inside, check]),
            result => Unresolved(result, outside, ClockUnresolvedReason.CorrectedTimeOutOfRange),
            result => Resolved(result, inside, boundary));
    }

    private static DateTimeOffset Utc(int day, int hour, int minute) =>
        new(2026, 6, day, hour, minute, 0, TimeSpan.Zero);

    private static void Resolved(ReconciledArrival result, ArrivalFact original, DateTimeOffset utc)
    {
        Assert.Equal(original, result.Arrival);
        Assert.Null(result.UnresolvedReason);
        var corrected = Assert.IsType<DateTimeOffset>(result.CorrectedUtc);
        Assert.Equal(utc, corrected);
        Assert.Equal(TimeSpan.Zero, corrected.Offset);
    }

    private static void Unresolved(ReconciledArrival result, ArrivalFact original, ClockUnresolvedReason reason)
    {
        Assert.Equal(original, result.Arrival);
        Assert.Null(result.CorrectedUtc);
        Assert.Equal(reason, result.UnresolvedReason);
    }
}
