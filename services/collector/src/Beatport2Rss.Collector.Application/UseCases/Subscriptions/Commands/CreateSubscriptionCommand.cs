using Beatport2Rss.Collector.Application.Extensions;
using Beatport2Rss.Collector.Application.Interfaces.Services;
using Beatport2Rss.Common.Domain.Beatport;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;
using Beatport2Rss.Common.FluentResults.Extensions;
using Beatport2Rss.Common.Miscellaneous.Exceptions;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Beatport2Rss.Collector.Application.UseCases.Subscriptions.Commands;

public sealed record CreateSubscriptionCommand(
    SubscriptionType Type,
    int BeatportId);

public sealed class CreateSubscriptionCommandHandler(
    ISubscriptionService subscriptionService,
    IUnitOfWork unitOfWork,
    ILogger<CreateSubscriptionCommand> logger)
{
    public async Task HandleAsync(CreateSubscriptionCommand command, CancellationToken cancellationToken)
    {
        CreateSubscriptionCommandLoggerMessages.Creating(logger, command.Type, command.BeatportId);

        var beatportId = BeatportId.Create(command.BeatportId);
        var subscriptionResult = await subscriptionService.EnsureSubscriptionExistsAsync(command.Type, beatportId, cancellationToken);
        if (subscriptionResult.IsFailed)
        {
            CreateSubscriptionCommandLoggerMessages.BeatportFailure(logger, subscriptionResult.Error.Message);

            if (subscriptionResult.HasRetryableError)
            {
                throw new RetryableException(subscriptionResult.Error.Message);
            }

            return;
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException dbUpdateException) when (dbUpdateException.IsUniqueViolation)
        {
            throw new RetryableException("Unique constraint violation.", dbUpdateException);
        }
    }
}

internal static partial class CreateSubscriptionCommandLoggerMessages
{
    [LoggerMessage(Level = LogLevel.Information, Message = "Creating {SubscriptionType} subscription {BeatportId}")]
    public static partial void Creating(ILogger logger, SubscriptionType subscriptionType, int beatportId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to get subscription details from Beatport: {ErrorMessage}")]
    public static partial void BeatportFailure(ILogger logger, string errorMessage);
}
