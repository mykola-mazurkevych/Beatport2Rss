using System.Text.Json.Serialization;

namespace Beatport2Rss.Common.Beatport.Models;

public sealed record BeatportSearchHit(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("name")] string Name);
