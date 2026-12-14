using Beatport2Rss.Api.Application.Interfaces.Messages;
using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Common.FluentResults.Extensions;

using FluentResults;

using Mediator;

namespace Beatport2Rss.Api.Application.Behaviors;

internal abstract class RequireTagBehavior<TMessage, TResult>(
    ITagQueryRepository tagQueryRepository)
    where TMessage : IMessage, IRequireUser, IRequireTag
    where TResult : Result
{
    public async ValueTask<TResult> Handle(
        TMessage message,
        MessageHandlerDelegate<TMessage, TResult> next,
        CancellationToken cancellationToken)
    {
        var exists = await tagQueryRepository.ExistsAsync(message.UserId, message.TagSlug, cancellationToken);

        return exists
            ? await next(message, cancellationToken)
            : (TResult)Result.NotFound(ErrorMessages.NotFound, message.TagSlug);
    }
}

internal abstract class RequireTagBehavior<TMessage, TResult, TResponse>(
    ITagQueryRepository tagQueryRepository)
    where TMessage : IMessage, IRequireUser, IRequireTag
    where TResult : Result<TResponse>
{
    public async ValueTask<TResult> Handle(
        TMessage message,
        MessageHandlerDelegate<TMessage, TResult> next,
        CancellationToken cancellationToken)
    {
        var exists = await tagQueryRepository.ExistsAsync(message.UserId, message.TagSlug, cancellationToken);

        return exists
            ? await next(message, cancellationToken)
            : (TResult)Result.NotFound(ErrorMessages.NotFound, message.TagSlug);
    }
}

#pragma warning disable SA1204 // Static elements should appear before instance elements

file static class ErrorMessages
{
    public const string NotFound = "Tag with slug '{0}' was not found.";
}
