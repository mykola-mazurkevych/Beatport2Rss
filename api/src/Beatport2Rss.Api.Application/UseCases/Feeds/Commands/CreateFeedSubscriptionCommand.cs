using Beatport2Rss.Api.Application.Interfaces.Messages;
using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Domain.Feeds;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;
using Beatport2Rss.Common.FluentResults.Extensions;
using Beatport2Rss.Common.IntegrationEvents;
using Beatport2Rss.Common.IntegrationEvents.Feeds;
using Beatport2Rss.Common.Miscellaneous.Interfaces;

using FluentResults;

using Mediator;

namespace Beatport2Rss.Api.Application.UseCases.Feeds.Commands;

public sealed record CreateFeedSubscriptionCommand(
    UserId UserId,
    Slug FeedSlug,
    Slug SubscriptionSlug) :
    ICommand<Result>, IRequireActiveUser, IRequireFeed, IRequireSubscription;

internal sealed class CreateFeedSubscriptionCommandHandler(
    IClock clock,
    IFeedCommandRepository feedCommandRepository,
    ISubscriptionQueryRepository subscriptionQueryRepository,
    IIntegrationEventOutbox integrationEventOutbox,
    IUnitOfWork unitOfWork) :
    ICommandHandler<CreateFeedSubscriptionCommand, Result>
{
    public async ValueTask<Result> Handle(
        CreateFeedSubscriptionCommand command,
        CancellationToken cancellationToken)
    {
        var feed = await feedCommandRepository.LoadWithSubscriptionsAsync(command.UserId, command.FeedSlug, cancellationToken);
        var subscriptionId = await subscriptionQueryRepository.LoadSubscriptionIdAsync(command.SubscriptionSlug, cancellationToken);

        if (feed.HasSubscription(subscriptionId))
        {
            return Result.Conflict("Subscription already exists in the feed.");
        }

        var feedSubscription = FeedSubscription.Create(
            feed.Id,
            subscriptionId,
            createdAt: clock.UtcNow);
        feed.AddSubscription(feedSubscription);
        feedCommandRepository.Update(feed);

        var feedSubscriptionCreated = new FeedSubscriptionCreated(
            Id: Guid.CreateVersion7(),
            OccurredAt: clock.UtcNow,
            feed.Id.Value,
            subscriptionId.Value);
        await integrationEventOutbox.EnqueueAsync(feedSubscriptionCreated, cancellationToken);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Ok();
    }
}
