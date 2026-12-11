using System.Text.Json.Serialization;

namespace PigeonRacing.Api.Contracts;

public sealed record RaceResultDto
{
    public RaceResultDto(string ring, decimal speedMPerMin)
    {
        Ring = ring;
        SpeedMPerMin = decimal.Round(speedMPerMin, 2, MidpointRounding.AwayFromZero);
    }

    [JsonPropertyName("ring")]
    public string Ring { get; }

    [JsonPropertyName("speed_m_per_min")]
    public decimal SpeedMPerMin { get; }
}
