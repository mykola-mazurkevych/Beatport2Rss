using Beatport2Rss.Api.Application.Dtos.Feeds;
using Beatport2Rss.Api.Application.Interfaces.Messages;
using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.ReadModels.Feeds;
using Beatport2Rss.Common.Beatport.Interfaces;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.Pagination.Interfaces;
using Beatport2Rss.Common.Pagination.Models;

using FluentResults;

using Mediator;

namespace Beatport2Rss.Api.Application.UseCases.Feeds.Queries;

public sealed record ListFeedSubscriptionsQuery(
    UserId UserId,
    Slug FeedSlug,
    CursorPaginationParameters Pagination) :
    IQuery<Result<CursorPage<FeedSubscriptionDto>>>, IRequireUser, IRequireFeed;

internal sealed class ListFeedSubscriptionsQueryHandler(
    IFeedQueryRepository feedQueryRepository,
    ICursorPageBuilder pageBuilder,
    IBeatportUriBuilder beatportUriBuilder) :
    IQueryHandler<ListFeedSubscriptionsQuery, Result<CursorPage<FeedSubscriptionDto>>>
{
    public async ValueTask<Result<CursorPage<FeedSubscriptionDto>>> Handle(
        ListFeedSubscriptionsQuery query,
        CancellationToken cancellationToken)
    {
        var page = await pageBuilder.BuildAsync<FeedSubscriptionPaginableReadModel, SubscriptionId>(
            feedQueryRepository.GetFeedSubscriptionPaginableReadModelsAsQueryable(query.UserId, query.FeedSlug),
            query.Pagination,
            cancellationToken);

        var subscriptions = page.Dtos
            .Select(subscription => new FeedSubscriptionDto(
                subscription.Id,
                subscription.Type,
                subscription.Name,
                subscription.Slug,
                beatportUriBuilder.Build(subscription.BeatportId.Value, subscription.BeatportSlug.Value),
                subscription.ImageUri,
                subscription.Country,
                subscription.CreatedAt))
            .ToList();

        return new CursorPage<FeedSubscriptionDto>(subscriptions, page.Info);
    }
}
