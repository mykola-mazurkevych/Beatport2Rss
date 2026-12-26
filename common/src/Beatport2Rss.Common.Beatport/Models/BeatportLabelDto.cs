using System.Text.Json.Serialization;

using Beatport2Rss.Common.Beatport.Interfaces.Models;

namespace Beatport2Rss.Common.Beatport.Models;

public sealed record BeatportLabelDto(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("slug")] string Slug,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("image")] BeatportImageDto Image) :
    IBeatportDto;
