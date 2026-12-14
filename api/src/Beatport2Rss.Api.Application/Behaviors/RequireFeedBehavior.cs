using Beatport2Rss.Api.Application.Interfaces.Messages;
using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Common.FluentResults.Extensions;

using FluentResults;

using Mediator;

namespace Beatport2Rss.Api.Application.Behaviors;

internal abstract class RequireFeedBehavior<TMessage, TResult>(
    IFeedQueryRepository feedQueryRepository)
    where TMessage : IMessage, IRequireUser, IRequireFeed
    where TResult : Result
{
    public async ValueTask<TResult> Handle(
        TMessage message,
        MessageHandlerDelegate<TMessage, TResult> next,
        CancellationToken cancellationToken)
    {
        var exists = await feedQueryRepository.ExistsAsync(message.UserId, message.FeedSlug, cancellationToken);

        return exists
            ? await next(message, cancellationToken)
            : (TResult)Result.NotFound(ErrorMessages.NotFound, message.FeedSlug);
    }
}

internal abstract class RequireFeedBehavior<TMessage, TResult, TResponse>(
    IFeedQueryRepository feedQueryRepository)
    where TMessage : IMessage, IRequireUser, IRequireFeed
    where TResult : Result<TResponse>
{
    public async ValueTask<TResult> Handle(
        TMessage message,
        MessageHandlerDelegate<TMessage, TResult> next,
        CancellationToken cancellationToken)
    {
        var exists = await feedQueryRepository.ExistsAsync(message.UserId, message.FeedSlug, cancellationToken);

        return exists
            ? await next(message, cancellationToken)
            : (TResult)Result.NotFound(ErrorMessages.NotFound, message.FeedSlug);
    }
}

#pragma warning disable SA1204 // Static elements should appear before instance elements

file static class ErrorMessages
{
    public const string NotFound = "Feed with slug '{0}' was not found.";
}
