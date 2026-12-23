namespace Beatport2Rss.Common.Pagination;

public sealed record Page<TDto>(
    IEnumerable<TDto> Dtos,
    PageInfo Info);
