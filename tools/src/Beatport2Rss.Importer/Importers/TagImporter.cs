using Beatport2Rss.Api.Application.UseCases.Tags.Commands;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.FluentResults.Extensions;
using Beatport2Rss.Importer.Attributes;
using Beatport2Rss.Importer.Interfaces;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

using Mediator;
using Spectre.Console;

using ApiTag = Beatport2Rss.Api.Domain.Tags.Tag;
using BuilderTag = Beatport2Rss.Builder.Domain.Tags.Tag;

namespace Beatport2Rss.Importer.Importers;

internal sealed class TagImporter(
    IQueryable<ApiTag> apiTags,
    IQueryable<BuilderTag> builderTags,
    IMediator mediator) :
    ImporterBase,
    IImporter
{
    public int ImportGroup => 1;

    public async Task ImportAsync(ImportContext context, CancellationToken cancellationToken = default)
    {
        var userId = UserId.Create(context.DestinationUserId);

        var (tagModels, nameToTagMap) = await LoadAsync(context, userId, cancellationToken);
        var slugs = await CreateAsync(userId, tagModels, nameToTagMap, cancellationToken);
        await MonitorAsync(slugs, cancellationToken);
    }

    private async Task<(IReadOnlyCollection<TagModel>, IReadOnlyDictionary<string, ApiTag>)> LoadAsync(
        ImportContext context,
        UserId userId,
        CancellationToken cancellationToken)
    {
        var getTagModelsTask = LoadLegacyDataAsync<TagModel>(
            context.LegacyDatabaseConnectionString,
            parameters: [new SqlParameter("@userId", context.SourceUserId) { SourceColumn = "UserId" }],
            cancellationToken);
        var getExistingTagsTask = apiTags
            .Where(tag => tag.UserId == userId)
            .ToListAsync(cancellationToken);

        await Task.WhenAll(getTagModelsTask, getExistingTagsTask);

        var tagModels = (await getTagModelsTask).ToList().AsReadOnly();
        var tags = await getExistingTagsTask;
        var nameToTagMap = tags.ToDictionary(tag => tag.Name.Value, StringComparer.OrdinalIgnoreCase).AsReadOnly();

        return (tagModels, nameToTagMap);
    }

    private async Task<IReadOnlyCollection<Slug>> CreateAsync(
        UserId userId,
        IReadOnlyCollection<TagModel> tagModels,
        IReadOnlyDictionary<string, ApiTag> nameToTagMap,
        CancellationToken cancellationToken)
    {
        var slugs = new HashSet<Slug>();
        foreach (var tagModel in tagModels)
        {
            if (nameToTagMap.ContainsKey(tagModel.Name))
            {
                AnsiConsole.WriteLine($"Tag '{tagModel.Name}' already exists");
                continue;
            }

            var command = new CreateTagCommand(userId, tagModel.Name);
            var result = await mediator.Send(command, cancellationToken);
            if (result.IsFailed)
            {
                AnsiConsole.WriteLine(result.Error.Message);
                continue;
            }

            slugs.Add(result.Value.Slug);
        }

        return slugs;
    }

    private async Task MonitorAsync(
        IReadOnlyCollection<Slug> slugs,
        CancellationToken cancellationToken)
    {
        if (slugs.Count == 0)
        {
            return;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(MonitorTimeout);
        var timeoutToken = timeout.Token;

        while (true)
        {
            var tagIds = await apiTags
                .Where(tag => slugs.Contains(tag.Slug))
                .Select(tag => tag.Id)
                .ToListAsync(timeoutToken);

            if (tagIds.Count == slugs.Count)
            {
                var builderTagsCount = await builderTags
                    .Where(tag => tagIds.Contains(tag.Id))
                    .CountAsync(timeoutToken);

                if (builderTagsCount == slugs.Count)
                {
                    AnsiConsole.WriteLine("All tags created.");
                    break;
                }
            }

            await Task.Delay(MonitorInterval, timeoutToken);
        }
    }

    [TableName("Tags")]
    private sealed record TagModel(string Name);
}