using System.Text;
using System.Text.Json;
using PigeonRacing.Api.Contracts;
using PigeonRacing.Core.Facts;
using Xunit;

namespace PigeonRacing.UnitTests.Contracts;

public class ProtocolContractTests
{
    [Fact]
    [Trait("Assumption", "A21")]
    [Trait("Assumption", "A22")]
    public async Task ReadAsync_Race_MapsOrdinalEntriesAndPreciseDistances()
    {
        var fact = Assert.IsType<RaceFact>(await ReadAsync("""
            {
              "race_id": " Race #1 ",
              "release_at": "2026-06-01T07:00:00.1234567Z",
              "entries": [
                {"ring": "z-ring", "loft_id": "loft!", "ignored": true},
                {"ring": "A ring", "loft_id": "Loft!"}
              ],
              "type": "race",
              "distances_m": {"loft!": 1200.25, "Loft!": 1234.567890123456789},
              "ignored": {"other": 123}
            }
            """, TestContext.Current.CancellationToken));

        Assert.Equal(" Race #1 ", fact.RaceId);
        Assert.Equal(new DateTimeOffset(2026, 6, 1, 7, 0, 0, TimeSpan.Zero).AddTicks(1_234_567), fact.ReleaseAt);
        Assert.Equal(TimeSpan.Zero, fact.ReleaseAt.Offset);
        Assert.Equal([new RaceEntry("A ring", "Loft!"), new RaceEntry("z-ring", "loft!")], fact.Entries);
        Assert.Equal(2, fact.DistancesM.Count);
        Assert.Equal(1234.567890123456789m, fact.DistancesM["Loft!"]);
        Assert.Equal(1200.25m, fact.DistancesM["loft!"]);
    }

    [Fact]
    [Trait("Assumption", "A19")]
    [Trait("Assumption", "A22")]
    public async Task ReadAsync_Arrival_MapsWithoutRaceOrTimerSetup()
    {
        var fact = Assert.IsType<ArrivalFact>(await ReadAsync("""
            {"type":"arrival","timer_id":"Timer #1","seq":9223372036854775807,
             "race_id":"future-race","ring":"UA-26-0001","clock":"2026-06-01T07:12:30+00:00"}
            """, TestContext.Current.CancellationToken));

        Assert.Equal(new ArrivalFact("Timer #1", long.MaxValue, "future-race", "UA-26-0001",
            new DateTimeOffset(2026, 6, 1, 7, 12, 30, TimeSpan.Zero)), fact);
        Assert.Equal(TimeSpan.Zero, fact.Clock.Offset);
    }

    [Fact]
    [Trait("Assumption", "A21")]
    [Trait("Assumption", "A22")]
    public async Task ReadAsync_PowerOn_PreservesResetClock()
    {
        var fact = Assert.IsType<PowerOnFact>(await ReadAsync("""
            {"type":"power_on","timer_id":"t","seq":3,"clock":"0001-01-01T00:00:00Z"}
            """, TestContext.Current.CancellationToken));

        Assert.Equal(new PowerOnFact("t", 3, DateTimeOffset.MinValue), fact);
        Assert.Equal(TimeSpan.Zero, fact.Clock.Offset);
    }

    [Fact]
    [Trait("Assumption", "A22")]
    public async Task ReadAsync_ClockCheck_PreservesBothObservations()
    {
        var fact = Assert.IsType<ClockCheckFact>(await ReadAsync("""
            {"type":"clock_check","timer_id":"t","seq":4,
             "clock":"1970-01-01T00:02:00Z","true_time":"2026-06-01T07:14:00Z"}
            """, TestContext.Current.CancellationToken));

        Assert.Equal(new ClockCheckFact("t", 4,
            new DateTimeOffset(1970, 1, 1, 0, 2, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 6, 1, 7, 14, 0, TimeSpan.Zero)), fact);
        Assert.Equal(TimeSpan.Zero, fact.TrueTime.Offset);
    }

    [Fact]
    [Trait("Assumption", "A22")]
    public async Task ReadAsync_RingReplaced_PreservesTheDirectedLink()
    {
        var fact = Assert.IsType<RingReplacedFact>(await ReadAsync("""
            {"type":"ring_replaced","old_ring":"Ring 1","new_ring":"ring 1"}
            """, TestContext.Current.CancellationToken));

        Assert.Equal(new RingReplacedFact("Ring 1", "ring 1"), fact);
    }

    [Theory]
    [Trait("Assumption", "A21")]
    [Trait("Assumption", "A22")]
    [InlineData("malformed JSON", "{", null)]
    [InlineData("multiple events", """{"type":"ring_replaced","old_ring":"A","new_ring":"B"} {}""", null)]
    [InlineData("batch", "[]", "object")]
    [InlineData("missing type", "{}", "type")]
    [InlineData("numeric type", """{"type":3}""", "type")]
    [InlineData("invalid Unicode type", """{"type":"\uD800"}""", "type")]
    [InlineData("unsupported type", """{"type":"race_end"}""", "type")]
    [InlineData("missing field", """{"type":"ring_replaced","old_ring":"A"}""", "new_ring")]
    [InlineData("null field", """{"type":"ring_replaced","old_ring":null,"new_ring":"B"}""", "old_ring")]
    [InlineData("quoted sequence",
        """{"type":"power_on","timer_id":"t","seq":"1","clock":"2026-06-01T07:12:30Z"}""", "seq")]
    [InlineData("fractional sequence",
        """{"type":"power_on","timer_id":"t","seq":1.5,"clock":"2026-06-01T07:12:30Z"}""", "seq")]
    [InlineData("sequence overflow",
        """{"type":"power_on","timer_id":"t","seq":9223372036854775808,"clock":"2026-06-01T07:12:30Z"}""", "seq")]
    [InlineData("missing zone",
        """{"type":"power_on","timer_id":"t","seq":1,"clock":"2026-06-01T07:12:30"}""", "clock")]
    [InlineData("non-UTC true time",
        """{"type":"clock_check","timer_id":"t","seq":1,"clock":"1970-01-01T00:00:00Z","true_time":"2026-06-01T07:12:30+01:00"}""",
        "true_time")]
    [InlineData("invalid calendar date",
        """{"type":"race","race_id":"r","release_at":"2026-02-30T07:00:00Z","entries":[],"distances_m":{}}""", "release_at")]
    [InlineData("null entry",
        """{"type":"race","race_id":"r","release_at":"2026-06-01T07:00:00Z","entries":[null],"distances_m":{}}""", "entries")]
    [InlineData("missing entry field",
        """{"type":"race","race_id":"r","release_at":"2026-06-01T07:00:00Z","entries":[{"ring":"A"}],"distances_m":{}}""",
        "loft_id")]
    [InlineData("missing loft distance",
        """{"type":"race","race_id":"r","release_at":"2026-06-01T07:00:00Z","entries":[{"ring":"A","loft_id":"L"}],"distances_m":{"l":1}}""",
        "distances_m")]
    [InlineData("negative distance",
        """{"type":"race","race_id":"r","release_at":"2026-06-01T07:00:00Z","entries":[],"distances_m":{"L":-1}}""", "distances_m")]
    [InlineData("quoted distance",
        """{"type":"race","race_id":"r","release_at":"2026-06-01T07:00:00Z","entries":[],"distances_m":{"L":"1"}}""", "distances_m")]
    [InlineData("distance overflow",
        """{"type":"race","race_id":"r","release_at":"2026-06-01T07:00:00Z","entries":[],"distances_m":{"L":1e100}}""", "distances_m")]
    public async Task ReadAsync_InvalidEvent_ReportsValidationError(string _, string json, string? field)
    {
        var exception = await Assert.ThrowsAnyAsync<JsonException>(() =>
            ReadAsync(json, TestContext.Current.CancellationToken));

        if (field is not null)
        {
            Assert.Contains(field, $"{exception.Path} {exception.Message}", StringComparison.Ordinal);
        }
    }

    [Fact]
    [Trait("Assumption", "A17")]
    [Trait("Assumption", "A23")]
    public void Serialize_RaceResults_WritesOnlyTheContractFieldsInResultOrder()
    {
        RaceResultDto[] results = [new("UA-26-0001", 1234.565m), new("UA-26-0002", 980.241m)];

        using var document = JsonDocument.Parse(JsonSerializer.Serialize(results, JsonSerializerOptions.Web));

        Assert.Equal(JsonValueKind.Array, document.RootElement.ValueKind);
        Assert.Collection(document.RootElement.EnumerateArray(),
            result => AssertResult(result, "UA-26-0001", 1234.57m),
            result => AssertResult(result, "UA-26-0002", 980.24m));
    }

    [Fact]
    [Trait("Assumption", "A24")]
    public void Serialize_EmptyRaceResults_WritesAnEmptyArray()
    {
        Assert.Equal("[]", JsonSerializer.Serialize(Array.Empty<RaceResultDto>(), JsonSerializerOptions.Web));
    }

    private static void AssertResult(JsonElement result, string ring, decimal speed)
    {
        Assert.Equal(JsonValueKind.Object, result.ValueKind);
        Assert.Equal(2, result.EnumerateObject().Count());
        Assert.Equal(ring, result.GetProperty("ring").GetString());
        Assert.Equal(speed, result.GetProperty("speed_m_per_min").GetDecimal());
    }

    private static async Task<EventFact> ReadAsync(string json, CancellationToken cancellationToken)
    {
        using var body = new MemoryStream(Encoding.UTF8.GetBytes(json));
        return await EventRequestReader.ReadAsync(body, cancellationToken);
    }
}
