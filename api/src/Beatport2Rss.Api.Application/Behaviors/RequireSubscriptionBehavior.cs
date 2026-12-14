using Beatport2Rss.Api.Application.Interfaces.Messages;
using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Common.FluentResults.Extensions;

using FluentResults;

using Mediator;

namespace Beatport2Rss.Api.Application.Behaviors;

internal abstract class RequireSubscriptionBehavior<TMessage, TResult>(
    ISubscriptionQueryRepository subscriptionQueryRepository)
    where TMessage : IMessage, IRequireSubscription
    where TResult : Result
{
    public async ValueTask<TResult> Handle(
        TMessage message,
        MessageHandlerDelegate<TMessage, TResult> next,
        CancellationToken cancellationToken)
    {
        var exists = await subscriptionQueryRepository.ExistsAsync(message.SubscriptionSlug, cancellationToken);

        return exists
            ? await next(message, cancellationToken)
            : (TResult)Result.NotFound(ErrorMessages.NotFound, message.SubscriptionSlug);
    }
}

internal abstract class RequireSubscriptionBehavior<TMessage, TResult, TResponse>(
    ISubscriptionQueryRepository subscriptionQueryRepository)
    where TMessage : IMessage, IRequireSubscription
    where TResult : Result<TResponse>
{
    public async ValueTask<TResult> Handle(
        TMessage message,
        MessageHandlerDelegate<TMessage, TResult> next,
        CancellationToken cancellationToken)
    {
        var exists = await subscriptionQueryRepository.ExistsAsync(message.SubscriptionSlug, cancellationToken);

        return exists
            ? await next(message, cancellationToken)
            : (TResult)Result.NotFound(ErrorMessages.NotFound, message.SubscriptionSlug);
    }
}

#pragma warning disable SA1204 // Static elements should appear before instance elements

file static class ErrorMessages
{
    public const string NotFound = "Subscription with slug '{0}' was not found.";
}
