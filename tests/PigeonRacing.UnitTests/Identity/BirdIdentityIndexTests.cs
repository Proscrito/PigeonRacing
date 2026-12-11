using PigeonRacing.Core.Facts;
using PigeonRacing.Core.Identity;
using Xunit;

namespace PigeonRacing.UnitTests.Identity;

public class BirdIdentityIndexTests
{
    [Fact]
    [Trait("Assumption", "A01")]
    public void ResolveRing_UnlinkedIdentifiers_StayDistinctAndVerbatim()
    {
        var index = new BirdIdentityIndex([new(" Ring #1 ", "new-ring")]);
        var entries = index.IndexEntries(Race(new(" Ring #1 ", "home"), new(" ring #1 ", "other")));

        Assert.Equal(" Ring #1 ", index.ResolveRing("new-ring"));
        Assert.Equal(" ring #1 ", index.ResolveRing(" ring #1 "));
        Assert.Equal(new RaceEntry(" ring #1 ", "other"), entries[" ring #1 "]);
        Assert.False(entries.ContainsKey(index.ResolveRing("Ring #1")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Assumption", "A02")]
    [Trait("Assumption", "A03")]
    public void IndexEntries_OriginalAndReplacementRings_MatchTheRegisteredEntry(bool registerReplacement)
    {
        var registered = new RaceEntry(registerReplacement ? "A-new" : "Z-old", "home");
        var arrivalRing = registerReplacement ? "Z-old" : "A-new";
        var index = new BirdIdentityIndex([new("Z-old", "A-new")]);

        Assert.Equal("Z-old", index.ResolveRing(arrivalRing));
        Assert.Equal(registered, index.IndexEntries(Race(registered))[index.ResolveRing(arrivalRing)]);
    }

    [Fact]
    [Trait("Assumption", "A02")]
    [Trait("Assumption", "A03")]
    public void ResolveRing_MultipleReplacements_IgnoreDeliveryOrderAndRetries()
    {
        var first = new RingReplacedFact("RH-A", "RH-B");
        var second = new RingReplacedFact("RH-B", "RH-C");
        RingReplacedFact[][] deliveries =
        [
            [first, second],
            [second, first],
            [first, second, second with { }],
            [second, first, second with { }],
            [second, second with { }, first]
        ];
        var registered = new RaceEntry("RH-A", "RH-home");
        var race = Race(registered);

        foreach (var delivery in deliveries)
        {
            var index = new BirdIdentityIndex(delivery);
            var entries = index.IndexEntries(race);

            Assert.Single(entries);
            foreach (var ring in new[] { "RH-A", "RH-B", "RH-C" })
            {
                Assert.Equal("RH-A", index.ResolveRing(ring));
                Assert.Equal(registered, entries[index.ResolveRing(ring)]);
            }
        }
    }

    [Fact]
    [Trait("Assumption", "A03")]
    [Trait("Assumption", "A04")]
    public void IndexEntries_LateLinkMatchesArrival_WithoutRenamingEitherRaceEntry()
    {
        var firstRace = Race(new RaceEntry("RH-A", "RH-home"));
        var nextRace = Race(new RaceEntry("RH-C", "RH-next-home")) with { RaceId = "ring-history-next" };
        var known = new RingReplacedFact("RH-B", "RH-C");
        var before = new BirdIdentityIndex([known]);
        var after = new BirdIdentityIndex([known, new("RH-A", "RH-B")]);

        Assert.False(before.IndexEntries(firstRace).ContainsKey(before.ResolveRing("RH-C")));
        Assert.Equal(new RaceEntry("RH-A", "RH-home"), after.IndexEntries(firstRace)[after.ResolveRing("RH-C")]);
        Assert.Equal(new RaceEntry("RH-C", "RH-next-home"), after.IndexEntries(nextRace)[after.ResolveRing("RH-C")]);
    }

    [Theory]
    [InlineData("branch")]
    [InlineData("merge")]
    [InlineData("self-cycle")]
    [InlineData("multi-hop-cycle")]
    [Trait("Assumption", "A05")]
    public void Constructor_ConflictingChain_RejectsSnapshot(string conflict)
    {
        RingReplacedFact[] replacements = conflict switch
        {
            "branch" => [new("A", "B"), new("A", "C")],
            "merge" => [new("A", "C"), new("B", "C")],
            "self-cycle" => [new("A", "A")],
            "multi-hop-cycle" => [new("W", "X"), new("A", "B"), new("C", "A"), new("B", "C")],
            _ => throw new ArgumentOutOfRangeException(nameof(conflict))
        };

        Assert.Throws<ArgumentException>("replacements", () => new BirdIdentityIndex(replacements));
        Assert.Throws<ArgumentException>("replacements", () => new BirdIdentityIndex(replacements.Reverse()));
    }

    [Fact]
    [Trait("Assumption", "A06")]
    public void IndexEntries_LateLinksExposeDuplicateRegistrations_WithholdsOnlyAmbiguousBird()
    {
        var unaffected = new RaceEntry("RH-other-bird", "unaffected");
        var race = Race(new("RH-X", "first"), new("RH-Y", "second"), new("RH-Z", "third"), unaffected);
        var before = new BirdIdentityIndex([]);
        var after = new BirdIdentityIndex([new("RH-X", "RH-Y"), new("RH-Y", "RH-Z")]);

        Assert.Equal(new RaceEntry("RH-Y", "second"), before.IndexEntries(race)[before.ResolveRing("RH-Y")]);
        var entries = after.IndexEntries(race);
        Assert.False(entries.ContainsKey(after.ResolveRing("RH-Y")));
        Assert.Equal(unaffected, Assert.Single(entries).Value);
    }

    private static RaceFact Race(params RaceEntry[] entries) =>
        new("ring-history", new DateTimeOffset(2026, 6, 4, 8, 0, 0, TimeSpan.Zero), entries,
            entries.ToDictionary(entry => entry.LoftId, _ => 12000m, StringComparer.Ordinal));
}
