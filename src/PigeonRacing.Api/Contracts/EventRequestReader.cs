using System.Collections.Frozen;
using System.Text.Json;
using System.Text.Json.Serialization;
using PigeonRacing.Core.Facts;

namespace PigeonRacing.Api.Contracts;

public static class EventRequestReader
{
    private static readonly JsonSerializerOptions RequestOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        Converters = { new UtcTimestampConverter() }
    };

    public static async Task<EventFact> ReadAsync(Stream body, CancellationToken cancellationToken)
    {
        using var document = await JsonDocument.ParseAsync(body, cancellationToken: cancellationToken);
        var payload = document.RootElement;
        if (payload.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException("Expected a single event object.");
        }

        return Deserialize<EventTypeRequest>(payload).Type switch
        {
            "race" => ToFact(Deserialize<RaceRequest>(payload)),
            "arrival" => ToFact(Deserialize<ArrivalRequest>(payload)),
            "power_on" => ToFact(Deserialize<PowerOnRequest>(payload)),
            "clock_check" => ToFact(Deserialize<ClockCheckRequest>(payload)),
            "ring_replaced" => ToFact(Deserialize<RingReplacedRequest>(payload)),
            _ => throw new JsonException("Unsupported event type.")
        };
    }

    private static T Deserialize<T>(JsonElement payload) where T : class =>
        payload.Deserialize<T>(RequestOptions) ?? throw new JsonException("Expected an event object.");

    private static RaceFact ToFact(RaceRequest request)
    {
        if (request.DistancesM.Values.Any(distance => distance < 0))
        {
            throw new JsonException("distances_m values must be nonnegative.");
        }

        var entries = OrderRaceEntries(request.Entries.Select(entry =>
        {
            if (entry is null)
            {
                throw new JsonException("entries must contain only entry objects.");
            }

            if (!request.DistancesM.ContainsKey(entry.LoftId))
            {
                throw new JsonException("distances_m must include a distance for every entered loft.");
            }

            return new RaceEntry(entry.Ring, entry.LoftId);
        })).ToArray();

        return new RaceFact(request.RaceId, request.ReleaseAt,
            Array.AsReadOnly(entries), request.DistancesM.ToFrozenDictionary(StringComparer.Ordinal));
    }

    internal static IOrderedEnumerable<RaceEntry> OrderRaceEntries(IEnumerable<RaceEntry> entries) =>
        entries.OrderBy(entry => entry.Ring, StringComparer.Ordinal)
            .ThenBy(entry => entry.LoftId, StringComparer.Ordinal);

    private static ArrivalFact ToFact(ArrivalRequest request) =>
        new(request.TimerId, request.Seq, request.RaceId, request.Ring, request.Clock);

    private static PowerOnFact ToFact(PowerOnRequest request) =>
        new(request.TimerId, request.Seq, request.Clock);

    private static ClockCheckFact ToFact(ClockCheckRequest request) =>
        new(request.TimerId, request.Seq, request.Clock, request.TrueTime);

    private static RingReplacedFact ToFact(RingReplacedRequest request) =>
        new(request.OldRing, request.NewRing);

    private sealed record EventTypeRequest(string Type);
    private sealed record RaceRequest(
        string RaceId, DateTimeOffset ReleaseAt, RaceEntryRequest?[] Entries, Dictionary<string, decimal> DistancesM);
    private sealed record RaceEntryRequest(string Ring, string LoftId);
    private sealed record ArrivalRequest(string TimerId, long Seq, string RaceId, string Ring, DateTimeOffset Clock);
    private sealed record PowerOnRequest(string TimerId, long Seq, DateTimeOffset Clock);
    private sealed record ClockCheckRequest(string TimerId, long Seq, DateTimeOffset Clock, DateTimeOffset TrueTime);
    private sealed record RingReplacedRequest(string OldRing, string NewRing);

    private sealed class UtcTimestampConverter : JsonConverter<DateTimeOffset>
    {
        public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.String ||
                reader.GetString() is not { } text ||
                !(text.EndsWith('Z') ||
                  text.EndsWith("+00:00", StringComparison.Ordinal) ||
                  text.EndsWith("-00:00", StringComparison.Ordinal)) ||
                !reader.TryGetDateTimeOffset(out var timestamp))
            {
                throw new JsonException("Expected an ISO 8601 timestamp with an explicit UTC offset.");
            }

            return timestamp;
        }

        public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value.ToUniversalTime());
    }
}
