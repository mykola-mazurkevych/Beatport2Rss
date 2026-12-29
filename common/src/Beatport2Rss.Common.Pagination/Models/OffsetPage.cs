namespace Beatport2Rss.Common.Pagination.Models;

public sealed record OffsetPage<TDto>(
    IEnumerable<TDto> Dtos,
    OffsetPageInfo Info);
