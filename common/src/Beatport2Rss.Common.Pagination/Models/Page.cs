namespace Beatport2Rss.Common.Pagination.Models;

public sealed record Page<TDto>(
    IEnumerable<TDto> Dtos,
    PageInfo Info);
