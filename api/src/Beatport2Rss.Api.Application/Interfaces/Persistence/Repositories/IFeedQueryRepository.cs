using Beatport2Rss.Api.Application.ReadModels.Feeds;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Users;

namespace Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;

public interface IFeedQueryRepository
{
    IQueryable<FeedPaginableReadModel> GetFeedPaginableReadModelsAsQueryable(UserId userId);

    IQueryable<FeedSubscriptionPaginableReadModel> GetFeedSubscriptionPaginableReadModelsAsQueryable(
        UserId userId,
        Slug feedSlug);

    Task<bool> ExistsAsync(
        UserId userId,
        Slug slug,
        CancellationToken cancellationToken = default);

    Task<bool> ExistsAsync(
        Slug slug,
        CancellationToken cancellationToken = default);

    Task<FeedDetailsReadModel> LoadFeedDetailsAsync(
        UserId userId,
        Slug slug,
        CancellationToken cancellationToken = default);
}
