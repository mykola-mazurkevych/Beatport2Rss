using Beatport2Rss.Common.Beatport.Models;

using Beatport2Rss.Common.Domain.Subscriptions;

using FluentResults;

namespace Beatport2Rss.Common.Beatport.Interfaces;

public interface IBeatportClient
{
    Task<Result<TBeatportDto?>> GetAsync<TBeatportDto>(
        int beatportId,
        CancellationToken cancellationToken = default)
        where TBeatportDto : BeatportDto;

    Task<Result<IReadOnlyList<BeatportSearchHit>>> SearchAsync(
        SubscriptionType type,
        string search,
        int page,
        int pageSize,
        CancellationToken cancellationToken);

    Task<Result<IReadOnlyCollection<int>>> SearchForIdsAsync<TBeatportDto>(
        IReadOnlyDictionary<string, string?> queryParameters,
        CancellationToken cancellationToken = default)
        where TBeatportDto : BeatportDto;
}
