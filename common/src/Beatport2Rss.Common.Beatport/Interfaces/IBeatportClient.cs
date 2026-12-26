using Beatport2Rss.Common.Beatport.Models;

using Beatport2Rss.Common.Pagination.Models;

using FluentResults;

namespace Beatport2Rss.Common.Beatport.Interfaces;

public interface IBeatportClient
{
    Task<Result<TBeatportDto?>> GetAsync<TBeatportDto>(
        int beatportId,
        CancellationToken cancellationToken = default)
        where TBeatportDto : BeatportDto;

    Task<Result<Page<BeatportNamedDto>>> SearchAsync<TBeatportDto>(
        IReadOnlyDictionary<string, string?> queryParameters,
        CancellationToken cancellationToken = default)
        where TBeatportDto : BeatportDto;
}
