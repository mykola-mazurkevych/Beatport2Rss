using Beatport2Rss.Api.Application.UseCases.Subscriptions.Commands;
using Beatport2Rss.Common.Domain.Beatport;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Importer.Interfaces;

using Microsoft.Extensions.DependencyInjection;

namespace Beatport2Rss.Importer.Importers;

internal sealed class SubscriptionImporter(IServiceScopeFactory scopeFactory) :
    ImporterBase(scopeFactory),
    IImporter
{
    public int ImportGroup => 1;

    public async Task ImportAsync(ImportContext context, CancellationToken cancellationToken = default)
    {
        var subscriptionModels = await LoadLegacyDataAsync<SubscriptionModel>(
            context.LegacyDatabaseConnectionString,
            commandText:
            """
            SELECT
                S.Type AS SubscriptionType,
                CAST(S.BeatportId as int) AS BeatportId
            FROM Subscriptions AS S
            WHERE EXISTS (
                SELECT 1
                FROM FeedSubscriptions AS FS
                    INNER JOIN Feeds AS F
                        ON F.Id = FS.FeedId
                WHERE FS.SubscriptionId = S.Id
                    AND F.UserId = @userId
            )
            OR EXISTS (
                SELECT 1
                FROM TagSubscriptions AS TS
                    INNER JOIN Tags AS T
                        ON T.Id = TS.TagId
                WHERE TS.SubscriptionId = S.Id
                    AND T.UserId = @userId
            )
            """,
            userId: context.SourceUserId,
            cancellationToken);

        foreach (var subscriptionModel in subscriptionModels)
        {
            var command = new RequestSubscriptionCommand(
                Enum.Parse<SubscriptionType>(subscriptionModel.SubscriptionType),
                BeatportId.Create(subscriptionModel.BeatportId));
            var result = await SendAsync(command, cancellationToken);
            LogResult(result);
        }
    }

    private sealed record SubscriptionModel(string SubscriptionType, int BeatportId);
}
