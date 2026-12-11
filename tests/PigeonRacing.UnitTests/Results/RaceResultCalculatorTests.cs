using PigeonRacing.Core.Facts;
using PigeonRacing.Core.Results;
using Xunit;

namespace PigeonRacing.UnitTests.Results;

public class RaceResultCalculatorTests
{
    private static readonly DateTimeOffset Release = new(2026, 6, 1, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    [Trait("Assumption", "A15")]
    [Trait("Assumption", "A28")]
    public void Calculate_SelectsFirstCorrectedEntryStrictlyAfterRelease()
    {
        var race = Race(new("A", "loft"), new("B", "loft"));
        TimerFact[] history =
        [
            Arrival("timer", 8, "successor", 8),
            Arrival("timer", 7, "unknown", 6),
            Arrival("timer", 6, "successor", 3, "other"),
            Arrival("timer", 5, "successor", 4),
            Arrival("timer", 4, "A", 2),
            Arrival("timer", 3, "B", 1),
            new ClockCheckFact("timer", 2, Release.AddMinutes(2), Release),
            new PowerOnFact("timer", 1, Release),
            Arrival("timer", 5, "successor", 4)
        ];

        Assert.Equal(new RaceResult("A", 500m),
            Assert.Single(RaceResultCalculator.Calculate(race, history, [new("A", "successor")])));
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, true, true)]
    [Trait("Assumption", "A13")]
    public void Calculate_WithholdsOnlyWhenUnresolvedArrivalCouldBeEarlier(
        bool sameTimer, bool preReleaseBound, bool expectedResult)
    {
        var race = Race(new RaceEntry("A", "loft"));
        var unknownTimer = sameTimer ? "timer" : "other-timer";
        TimerFact[] history =
        [
            new PowerOnFact(unknownTimer, 1, Release),
            Arrival(unknownTimer, 2, "successor", -10),
            new PowerOnFact("timer", 3, Release.AddMinutes(preReleaseBound ? -2 : 1)),
            Arrival("timer", 4, "other-bird", preReleaseBound ? -1 : 1, "other"),
            Arrival("timer", 5, "A", 10),
            new ClockCheckFact("timer", 6, Release.AddMinutes(11), Release.AddMinutes(11))
        ];

        var results = RaceResultCalculator.Calculate(race, history, [new("A", "successor")]);
        if (expectedResult)
        {
            Assert.Equal(new RaceResult("A", 100m), Assert.Single(results));
        }
        else
        {
            Assert.Empty(results);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("Assumption", "A13")]
    public void Calculate_LaterSequenceExemptsUnresolvedArrivalOnlyOnSameTimer(bool sameTimer)
    {
        var race = Race(new RaceEntry("A", "loft"));
        var unknownTimer = sameTimer ? "timer" : "other-timer";
        TimerFact[] history =
        [
            Arrival("timer", 1, "A", 2),
            new PowerOnFact(unknownTimer, 2, Release),
            Arrival(unknownTimer, 3, "A", -1)
        ];

        var results = RaceResultCalculator.Calculate(race, history, []);
        if (sameTimer)
        {
            Assert.Equal(new RaceResult("A", 500m), Assert.Single(results));
        }
        else
        {
            Assert.Empty(results);
        }
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [Trait("Assumption", "A12")]
    [Trait("Assumption", "A13")]
    public void Calculate_PreReleaseCheckBoundsOnlyWhenItsEpochIsConsistent(bool conflict, bool sameTimer)
    {
        var boundTimer = sameTimer ? "timer" : "other";
        TimerFact[] history =
        [
            new PowerOnFact("timer", 1, Release),
            Arrival("timer", 2, "A", -20),
            new PowerOnFact(boundTimer, 3, Release),
            new ClockCheckFact(boundTimer, 4, Release, Release.AddMinutes(-5)),
            new ClockCheckFact(boundTimer, 5, Release.AddMinutes(1), Release.AddMinutes(conflict ? -3 : -4)),
            Arrival("selected", 1, "A", 10)
        ];

        var results = RaceResultCalculator.Calculate(Race(new RaceEntry("A", "loft")), history.Reverse(), []);
        if (!conflict && sameTimer)
        {
            Assert.Equal(new RaceResult("A", 100m), Assert.Single(results));
        }
        else
        {
            Assert.Empty(results);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Assumption", "A12")]
    [Trait("Assumption", "A13")]
    public void Calculate_ContradictoryCheckCannotSupplyEitherSequenceBound(bool preRelease)
    {
        TimerFact[] history = preRelease
            ? [
                new PowerOnFact("timer", 1, Release),
                Arrival("timer", 2, "A", 1),
                new PowerOnFact("timer", 3, Release),
                new ClockCheckFact("timer", 4, Release, Release.AddMinutes(-5)),
                new ClockCheckFact("timer", 5, Release, Release.AddMinutes(5)),
                Arrival("selected", 1, "A", 10)
            ]
            : [
                new ClockCheckFact("timer", 1, Release, Release.AddMinutes(15)),
                new PowerOnFact("timer", 2, Release),
                Arrival("timer", 3, "A", 1),
                Arrival("selected", 1, "A", 10)
            ];

        Assert.Empty(RaceResultCalculator.Calculate(Race(new RaceEntry("A", "loft")), history, []));
    }

    [Theory]
    [InlineData(9, false)]
    [InlineData(10, false)]
    [InlineData(15, false)]
    [InlineData(15, true)]
    [Trait("Assumption", "A13")]
    public void Calculate_UsesFirstSameTimerObservationAtOrAfterSelectedArrival(int boundMinutes, bool check)
    {
        TimerFact bound = check
            ? new ClockCheckFact("timer", 1, Release.AddMinutes(boundMinutes), Release.AddMinutes(boundMinutes))
            : Arrival("timer", 1, "other-bird", boundMinutes, "other-race");
        TimerFact[] history =
        [
            Arrival("selected", 1, "A", 10),
            bound,
            new PowerOnFact("timer", 2, Release),
            Arrival("timer", 3, "A", 1),
            new PowerOnFact("timer", 4, Release),
            new ClockCheckFact("timer", 5, Release, Release.AddMinutes(boundMinutes)),
            Arrival("timer", 6, "other-bird", 0, "other-race")
        ];

        var results = RaceResultCalculator.Calculate(Race(new RaceEntry("A", "loft")), history.Reverse(), []);
        if (boundMinutes >= 10)
        {
            Assert.Equal(new RaceResult("A", 100m), Assert.Single(results));
        }
        else
        {
            Assert.Empty(results);
        }
    }

    [Fact]
    [Trait("Assumption", "A16")]
    [Trait("Assumption", "A17")]
    public void Calculate_RanksUnroundedSpeedThenRegisteredRingAndRoundsExactTickMidpoint()
    {
        var race = new RaceFact("race", Release,
            [new("A", "slower"), new("Z", "faster"), new("a", "faster"), new("B", "season")],
            new Dictionary<string, decimal>
            {
                ["slower"] = 1.503m,
                ["faster"] = 1.506m,
                ["season"] = 591300.000000001875m
            });
        TimerFact[] history =
        [
            new ArrivalFact("timer", 1, "race", "0-successor", Release.AddSeconds(90)),
            new ArrivalFact("timer", 2, "race", "a", Release.AddSeconds(90)),
            new ArrivalFact("timer", 3, "race", "A", Release.AddSeconds(90)),
            new ArrivalFact("timer", 4, "race", "B", Release.AddDays(365).AddTicks(1))
        ];

        Assert.Equal(
            [new("B", 1.13m), new("Z", 1.00m), new("a", 1.00m), new("A", 1.00m)],
            RaceResultCalculator.Calculate(race, history, [new("Z", "0-successor")]));
    }

    [Fact]
    [Trait("Assumption", "A16")]
    public void Calculate_SupportsRepresentableLargeSpeedAndSurfacesOverflow()
    {
        var race = new RaceFact("race", Release, [new("A", "loft")],
            new Dictionary<string, decimal> { ["loft"] = decimal.MaxValue });

        Assert.Equal(new RaceResult("A", decimal.MaxValue),
            Assert.Single(RaceResultCalculator.Calculate(race, [Arrival("timer", 1, "A", 1)], [])));
        Assert.Throws<OverflowException>(() => RaceResultCalculator.Calculate(race,
            [new ArrivalFact("timer", 1, "race", "A", Release.AddSeconds(30))], []));
    }

    private static RaceFact Race(params RaceEntry[] entries) =>
        new("race", Release, entries, new Dictionary<string, decimal> { ["loft"] = 1000m });

    private static ArrivalFact Arrival(string timer, long seq, string ring, int minutes, string race = "race") =>
        new(timer, seq, race, ring, Release.AddMinutes(minutes));
}
