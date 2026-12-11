using PigeonRacing.Core.Facts;

namespace PigeonRacing.Core.Identity;

public sealed class BirdIdentityIndex
{
    private readonly Dictionary<string, string> canonicalRings = new(StringComparer.Ordinal);

    public BirdIdentityIndex(IEnumerable<RingReplacedFact> replacements)
    {
        ArgumentNullException.ThrowIfNull(replacements);

        var successors = new Dictionary<string, string>(StringComparer.Ordinal);
        var replacedBy = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (oldRing, newRing) in replacements)
        {
            if (successors.TryGetValue(oldRing, out var existing))
            {
                if (!StringComparer.Ordinal.Equals(existing, newRing))
                {
                    throw new ArgumentException("Ring replacement chains cannot branch.", nameof(replacements));
                }

                continue;
            }

            if (!replacedBy.Add(newRing))
            {
                throw new ArgumentException("Ring replacement chains cannot merge.", nameof(replacements));
            }

            successors.Add(oldRing, newRing);
        }

        foreach (var root in successors.Keys)
        {
            if (replacedBy.Contains(root))
            {
                continue;
            }

            var ring = root;
            while (successors.TryGetValue(ring, out var nextRing))
            {
                canonicalRings.Add(nextRing, root);
                ring = nextRing;
            }
        }

        // With at most one predecessor and successor, only cyclic links are unreachable from a root.
        if (canonicalRings.Count != successors.Count)
        {
            throw new ArgumentException("Ring replacement chains cannot contain cycles.", nameof(replacements));
        }
    }

    /// <summary>Returns the original ring in this snapshot, or the supplied ring if it has no predecessor.</summary>
    public string ResolveRing(string ring) => canonicalRings.GetValueOrDefault(ring, ring);

    /// <summary>Indexes unchanged race entries by resolved ring, excluding ambiguous identities.</summary>
    public IReadOnlyDictionary<string, RaceEntry> IndexEntries(RaceFact race)
    {
        var entries = new Dictionary<string, RaceEntry>(StringComparer.Ordinal);
        var ambiguousRings = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in race.Entries)
        {
            var ring = ResolveRing(entry.Ring);
            if (!ambiguousRings.Contains(ring) && !entries.TryAdd(ring, entry))
            {
                entries.Remove(ring);
                ambiguousRings.Add(ring);
            }
        }

        return entries;
    }
}
