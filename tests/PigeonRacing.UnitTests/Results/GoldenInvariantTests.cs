using System.Text;
using System.Text.Json;
using PigeonRacing.Api.Contracts;
using PigeonRacing.Core.Facts;
using PigeonRacing.Core.Results;
using Xunit;

namespace PigeonRacing.UnitTests.Results;

public class GoldenInvariantTests
{
    private static readonly int[] Seeds = [17, 103, 2026];

    public static TheoryData<string, string, string> FinalRaces => new()
    {
        { "clock-epochs", "clock-epochs", "expected.json" },
        { "clock-epochs", "clock-epochs-later", "expected-later-race.json" },
        { "reverse-calibration", "reverse-calibration", "expected.json" },
        { "ring-history", "ring-history", "expected.json" },
        { "ring-history", "ring-history-next", "expected-next-race.json" },
        { "season-day", "season-day", "expected.json" },
        { "uncertain-arrivals", "uncertain-arrivals", "expected.json" }
    };

    public static TheoryData<string, string, string, int> SeededRaces
    {
        get
        {
            TheoryData<string, string, string, int> rows = new();
            foreach (var row in FinalRaces)
            {
                var (scenario, raceId, expectedFile) = row.Data;
                foreach (var seed in Seeds)
                    rows.Add(scenario, raceId, expectedFile, seed);
            }

            return rows;
        }
    }

    public static TheoryData<string, int> SeededScenarios
    {
        get
        {
            TheoryData<string, int> rows = new();
            foreach (var scenario in FinalRaces.Select(row => row.Data.Item1).Distinct(StringComparer.Ordinal))
            {
                foreach (var seed in Seeds)
                    rows.Add(scenario, seed);
            }

            return rows;
        }
    }

    [Theory]
    [MemberData(nameof(SeededScenarios))]
    [Trait("Assumption", "A18")]
    public async Task SeededReplay_PreservesAcceptedSnapshot(string scenario, int seed)
    {
        var facts = await ReadFactsAsync(scenario, TestContext.Current.CancellationToken);
        var deliveries = Replay(facts, seed);
        var baseline = Accept(facts).ToArray();
        var replay = Accept(deliveries).ToDictionary(KeyOf);

        Assert.False(facts.Concat(facts).SequenceEqual(deliveries), $"{scenario}, seed {seed}: replay was not shuffled.");
        Assert.Equal(facts.Select(KeyOf).Distinct().Count(), baseline.Length);
        Assert.Equal(baseline.Length, replay.Count);
        foreach (var expected in baseline)
        {
            var key = KeyOf(expected);
            Assert.Equal(2 * facts.Count(fact => KeyOf(fact) == key),
                deliveries.Count(fact => KeyOf(fact) == key));
            Assert.True(replay.TryGetValue(key, out var actual) && SameFact(expected, actual),
                $"{scenario}, seed {seed}: accepted fact {key} changed or disappeared.");
        }
    }

    [Theory]
    [MemberData(nameof(FinalRaces))]
    [Trait("Assumption", "A13")]
    [Trait("Assumption", "A15")]
    [Trait("Assumption", "A16")]
    [Trait("Assumption", "A17")]
    public async Task FinalBaseline_MatchesGoldenResults(string scenario, string raceId, string expectedFile)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var facts = await ReadFactsAsync(scenario, cancellationToken);
        await AssertFinalResultsAsync(scenario, raceId, expectedFile, facts, cancellationToken);
    }

    [Theory]
    [MemberData(nameof(SeededRaces))]
    [Trait("Assumption", "A02")]
    [Trait("Assumption", "A08")]
    [Trait("Assumption", "A12")]
    [Trait("Assumption", "A14")]
    [Trait("Assumption", "A18")]
    public async Task SeededReplay_MatchesGoldenResults(string scenario, string raceId, string expectedFile, int seed)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var facts = await ReadFactsAsync(scenario, cancellationToken);
        await AssertFinalResultsAsync(scenario, raceId, expectedFile, Replay(facts, seed), cancellationToken);
    }

    private static async Task AssertFinalResultsAsync(string scenario, string raceId, string expectedFile,
        IEnumerable<EventFact> deliveries, CancellationToken cancellationToken)
    {
        using var oracle = await ReadJsonAsync(scenario, expectedFile, cancellationToken);
        var expected = oracle.RootElement.EnumerateArray().Select(row =>
            (row.GetProperty("ring").GetString()!, row.GetProperty("speed_m_per_min").GetDecimal())).ToArray();
        var accepted = Accept(deliveries).ToArray();
        var race = Assert.Single(accepted.OfType<RaceFact>(), fact => fact.RaceId == raceId);
        var actual = RaceResultCalculator.Calculate(race, accepted.OfType<TimerFact>(), accepted.OfType<RingReplacedFact>())
            .Select(result => (result.Ring, result.SpeedMPerMin)).ToArray();

        Assert.True(expected.SequenceEqual(actual),
            $"{scenario}/{raceId}: expected [{string.Join(", ", expected)}], actual [{string.Join(", ", actual)}].");
    }

    private static async Task<EventFact[]> ReadFactsAsync(string scenario, CancellationToken cancellationToken)
    {
        using var document = await ReadJsonAsync(scenario, "events.json", cancellationToken);
        var facts = new List<EventFact>();
        foreach (var item in document.RootElement.EnumerateArray())
        {
            using var body = new MemoryStream(Encoding.UTF8.GetBytes(item.GetRawText()));
            facts.Add(await EventRequestReader.ReadAsync(body, cancellationToken));
        }

        return facts.ToArray();
    }

    private static async Task<JsonDocument> ReadJsonAsync(string scenario, string file, CancellationToken cancellationToken)
    {
        using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "scenarios", scenario, file));
        return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
    }

    private static EventFact[] Replay(EventFact[] facts, int seed)
    {
        var deliveries = facts.Concat(facts).ToArray();
        new Random(seed).Shuffle(deliveries.AsSpan());
        return deliveries;
    }

    private static IEnumerable<EventFact> Accept(IEnumerable<EventFact> deliveries)
    {
        Dictionary<FactKey, EventFact> accepted = new();
        foreach (var fact in deliveries)
        {
            var key = KeyOf(fact);
            if (accepted.TryAdd(key, fact))
                yield return fact;
            else
                Assert.True(SameFact(accepted[key], fact), $"Golden input contains conflicting facts for {key}.");
        }
    }

    private static FactKey KeyOf(EventFact fact) => fact switch
    {
        RaceFact race => new("race", race.RaceId),
        TimerFact timer => new("timer", timer.TimerId, Sequence: timer.Seq),
        RingReplacedFact link => new("replacement", link.OldRing, NewRing: link.NewRing),
        _ => throw new ArgumentOutOfRangeException(nameof(fact), fact.GetType().Name, "Unknown golden event type.")
    };

    private static bool SameFact(EventFact expected, EventFact actual) =>
        expected is RaceFact left && actual is RaceFact right
            ? left.RaceId == right.RaceId && left.ReleaseAt == right.ReleaseAt
                && left.Entries.SequenceEqual(right.Entries)
                && left.DistancesM.Count == right.DistancesM.Count
                && left.DistancesM.All(pair => right.DistancesM.TryGetValue(pair.Key, out var distance) && distance == pair.Value)
            : expected == actual;

    private readonly record struct FactKey(string Kind, string Id, long? Sequence = null, string? NewRing = null);
}
