using Beatport2Rss.Common.Beatport.Interfaces.Models;

using FluentResults;

namespace Beatport2Rss.Common.Beatport.Interfaces;

public interface IBeatportClient
{
    Task<Result<TBeatportDto?>> GetAsync<TBeatportDto>(
        int beatportId,
        CancellationToken cancellationToken = default)
        where TBeatportDto : IBeatportDto;

    Task<Result<(IReadOnlyCollection<IBeatportDto> Items, int TotalItemsCount)>> SearchAsync<TBeatportDto>(
        IReadOnlyDictionary<string, string?> queryParameters,
        CancellationToken cancellationToken = default)
        where TBeatportDto : IBeatportDto;

    Task<Result<(IReadOnlyCollection<IBeatportDto> Items, int TotalItemsCount)>> SearchAsync<TBeatportDto>(
        int page,
        int? perPage,
        IReadOnlyDictionary<string, string?> queryParameters,
        CancellationToken cancellationToken = default)
        where TBeatportDto : IBeatportDto;
}
