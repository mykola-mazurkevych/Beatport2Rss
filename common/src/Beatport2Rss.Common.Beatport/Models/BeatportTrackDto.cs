using System.Text.Json.Serialization;

using Beatport2Rss.Common.Beatport.Interfaces.Models;

namespace Beatport2Rss.Common.Beatport.Models;

public sealed record BeatportTrackDto(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("slug")] string Slug,
    [property: JsonPropertyName("number")] int Number,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("mix_name")] string MixName,
    [property: JsonPropertyName("length_ms")] int LengthMilliseconds,
    [property: JsonPropertyName("sample_url")] Uri SampleUri,
    [property: JsonPropertyName("genre")] BeatportGenreDto Genre,
    [property: JsonPropertyName("artists")] IReadOnlyCollection<BeatportReleaseArtistDto> Artists,
    [property: JsonPropertyName("remixers")] IReadOnlyCollection<BeatportReleaseArtistDto> Remixers) :
    IBeatportDto;
