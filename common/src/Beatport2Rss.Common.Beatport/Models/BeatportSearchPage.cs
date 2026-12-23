namespace Beatport2Rss.Common.Beatport.Models;

public sealed record BeatportSearchPage(IReadOnlyList<BeatportSearchHit> Items, bool HasNext, int TotalCount);
