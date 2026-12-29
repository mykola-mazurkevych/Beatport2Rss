namespace Beatport2Rss.Common.Pagination.Models;

public sealed record CursorPage<TDto>(
    IEnumerable<TDto> Dtos,
    CursorPageInfo Info);
