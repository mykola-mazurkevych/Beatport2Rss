using Beatport2Rss.Api.Application.Interfaces.Messages;
using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;
using Beatport2Rss.Common.IntegrationEvents;
using Beatport2Rss.Common.IntegrationEvents.Subscriptions;
using Beatport2Rss.Common.Miscellaneous.Interfaces;

using FluentResults;

using Mediator;

namespace Beatport2Rss.Api.Application.UseCases.Subscriptions.Commands;

public sealed record DeleteSubscriptionTagsCommand(
    UserId UserId,
    Slug SubscriptionSlug) :
    ICommand<Result>, IRequireActiveUser, IRequireSubscription;

internal sealed class DeleteSubscriptionTagsCommandHandler(
    ISubscriptionCommandRepository subscriptionCommandRepository,
    IClock clock,
    IIntegrationEventOutbox integrationEventOutbox,
    IUnitOfWork unitOfWork) :
    ICommandHandler<DeleteSubscriptionTagsCommand, Result>
{
    public async ValueTask<Result> Handle(
        DeleteSubscriptionTagsCommand command,
        CancellationToken cancellationToken)
    {
        var subscription = await subscriptionCommandRepository.LoadWithTagsAsync(command.SubscriptionSlug, cancellationToken);

        foreach (var tag in subscription.Tags)
        {
            var subscriptionTagDeleted = new SubscriptionTagDeleted(
                Id: Guid.CreateVersion7(),
                OccurredAt: clock.UtcNow,
                subscription.Id.Value,
                tag.TagId.Value);
            await integrationEventOutbox.EnqueueAsync(subscriptionTagDeleted, cancellationToken);
        }

        subscription.RemoveTags();

        subscriptionCommandRepository.Update(subscription);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Ok();
    }
}
