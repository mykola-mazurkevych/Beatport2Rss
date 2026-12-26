using System.Text.Json.Serialization;

using Beatport2Rss.Common.Beatport.Interfaces.Models;
using Beatport2Rss.Common.Beatport.JsonConverters;

namespace Beatport2Rss.Common.Beatport.Models;

public sealed record BeatportArtistDto(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("slug")] string Slug,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("image")] BeatportImageDto Image,
    [property: JsonPropertyName("bio")] string? Bio,
    [property: JsonPropertyName("website")] [property: JsonConverter(typeof(UriJsonConverter))] Uri? Website) :
    IBeatportDto;
