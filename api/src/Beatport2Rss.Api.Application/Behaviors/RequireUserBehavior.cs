#pragma warning disable CA1863

using System.Globalization;

using Beatport2Rss.Api.Application.Interfaces.Messages;
using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Domain.Users;
using Beatport2Rss.Common.FluentResults.Extensions;

using FluentResults;

using Mediator;

namespace Beatport2Rss.Api.Application.Behaviors;

internal abstract class RequireUserBehavior<TMessage, TResult>(
    IUserQueryRepository userQueryRepository)
    where TMessage : IMessage, IRequireActiveUser
    where TResult : Result
{
    public async ValueTask<TResult> Handle(
        TMessage message,
        MessageHandlerDelegate<TMessage, TResult> next,
        CancellationToken cancellationToken)
    {
        var userStatusDetails = await userQueryRepository.LoadUserStatusDetailsAsync(message.UserId, cancellationToken);

        return userStatusDetails.Status switch
        {
            UserStatus.Inactive => (TResult)Result.Forbidden(ErrorMessages.Forbidden),
            UserStatus.Pending or UserStatus.Active => await next(message, cancellationToken),
            _ => throw new NotSupportedException(string.Format(CultureInfo.InvariantCulture, ErrorMessages.NotSupported, userStatusDetails.Status)),
        };
    }
}

internal abstract class RequireUserBehavior<TMessage, TResult, TResponse>(
    IUserQueryRepository userQueryRepository)
    where TMessage : IMessage, IRequireActiveUser
    where TResult : Result<TResponse>
{
    public async ValueTask<TResult> Handle(
        TMessage message,
        MessageHandlerDelegate<TMessage, TResult> next,
        CancellationToken cancellationToken)
    {
        var userStatusDetails = await userQueryRepository.LoadUserStatusDetailsAsync(message.UserId, cancellationToken);

        return userStatusDetails.Status switch
        {
            UserStatus.Inactive => (TResult)Result.Forbidden(ErrorMessages.Forbidden),
            UserStatus.Pending or UserStatus.Active => await next(message, cancellationToken),
            _ => throw new NotSupportedException(string.Format(CultureInfo.InvariantCulture, ErrorMessages.NotSupported, userStatusDetails.Status)),
        };
    }
}

#pragma warning disable SA1204 // Static elements should appear before instance elements

file static class ErrorMessages
{
    public const string Forbidden = "The user is not active to perform this action.";
    public const string NotSupported = "User status '{0}' is not supported.";
}
