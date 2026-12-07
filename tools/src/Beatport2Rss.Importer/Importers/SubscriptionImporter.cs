using Beatport2Rss.Api.Application.UseCases.Subscriptions.Commands;
using Beatport2Rss.Common.Domain.Beatport;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Importer.Interfaces;

using Mediator;

namespace Beatport2Rss.Importer.Importers;

internal sealed class SubscriptionImporter(IMediator mediator) :
    ImporterBase,
    IImporter
{
    public int ImportGroup => 1;

    public async Task ImportAsync(ImportContext context, CancellationToken cancellationToken = default)
    {
        var subscriptionModels = await LoadLegacyDataAsync<SubscriptionModel>(
            context.LegacyDatabaseConnectionString,
            commandText: """
                SELECT DISTINCT BeatportId, Type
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

        await CreateAsync(subscriptionModels, cancellationToken);
    }

    internal async Task CreateAsync(
        IReadOnlyCollection<SubscriptionModel> subscriptionModels,
        CancellationToken cancellationToken)
    {
        foreach (var subscriptionModel in subscriptionModels)
        {
            var type = Enum.Parse<SubscriptionType>(subscriptionModel.Type);
            var beatportId = BeatportId.Create(subscriptionModel.BeatportId);
            var result = await mediator.Send(new RequestSubscriptionCommand(type, beatportId), cancellationToken);
            ReportErrors(result);
        }
    }

    internal sealed record SubscriptionModel(int BeatportId, string Type);
}
