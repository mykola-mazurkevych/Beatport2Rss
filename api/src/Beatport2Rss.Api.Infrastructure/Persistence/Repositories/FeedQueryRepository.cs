using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.ReadModels.Feeds;
using Beatport2Rss.Api.Infrastructure.Persistence.QueryModels;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Feeds;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Repositories;

namespace Beatport2Rss.Api.Infrastructure.Persistence.Repositories;

internal sealed class FeedQueryRepository(
    IQueryable<FeedQueryModel> feedQueryModels,
    IQueryable<FeedSubscriptionQueryModel> feedSubscriptionQueryModels) :
    QueryRepository<FeedQueryModel, FeedId>(feedQueryModels),
    IFeedQueryRepository
{
    private readonly IQueryable<FeedQueryModel> _feedQueryModels = feedQueryModels;

    public IQueryable<FeedPaginableReadModel> GetFeedPaginableReadModelsAsQueryable(UserId userId) =>
        _feedQueryModels
            .Where(feedQueryModel => feedQueryModel.UserId == userId)
            .Select(feedQueryModel => new FeedPaginableReadModel
            {
                Id = feedQueryModel.Id,
                CreatedAt = feedQueryModel.CreatedAt,
                Name = feedQueryModel.Name,
                Slug = feedQueryModel.Slug,
                AuthorName = feedQueryModel.AuthorName,
                IsActive = feedQueryModel.IsActive,
                SubscriptionsCount = feedQueryModel.SubscriptionsCount,
            });

    public IQueryable<FeedSubscriptionPaginableReadModel> GetFeedSubscriptionPaginableReadModelsAsQueryable(
        UserId userId,
        Slug feedSlug) =>
        feedSubscriptionQueryModels
            .Where(subscription => subscription.UserId == userId && subscription.FeedSlug == feedSlug)
            .Select(subscription => new FeedSubscriptionPaginableReadModel
            {
                Id = subscription.SubscriptionId,
                CreatedAt = subscription.CreatedAt,
                Type = subscription.Type,
                Name = subscription.Name,
                Slug = subscription.Slug,
                BeatportId = subscription.BeatportId,
                BeatportSlug = subscription.BeatportSlug,
                ImageUri = subscription.ImageUri,
                Country = subscription.Country,
            });

    public Task<bool> ExistsAsync(
        UserId userId,
        Slug slug,
        CancellationToken cancellationToken = default) =>
        ExistsAsync(
            feedQueryModel =>
                feedQueryModel.UserId == userId &&
                feedQueryModel.Slug == slug,
            cancellationToken);

    public Task<bool> ExistsAsync(
        Slug slug,
        CancellationToken cancellationToken = default) =>
        ExistsAsync(
            feedQueryModel => feedQueryModel.Slug == slug,
            cancellationToken);

    public async Task<FeedDetailsReadModel> LoadFeedDetailsAsync(
        UserId userId,
        Slug slug,
        CancellationToken cancellationToken = default) =>
        await LoadAsync(
            feedQueryModel =>
                feedQueryModel.UserId == userId &&
                feedQueryModel.Slug == slug,
            feedQueryModel => new FeedDetailsReadModel(
                feedQueryModel.Id,
                feedQueryModel.Name,
                feedQueryModel.Slug,
                feedQueryModel.AuthorName,
                feedQueryModel.IsActive,
                feedQueryModel.CreatedAt,
                feedQueryModel.SubscriptionsCount,
                feedQueryModel.Description),
            cancellationToken);
}
