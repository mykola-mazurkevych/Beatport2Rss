using Beatport2Rss.Api.Application.UseCases.Tags.Commands;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Tags;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.FluentResults.Extensions;
using Beatport2Rss.Importer.Interfaces;

using Light.GuardClauses.FrameworkExtensions;

using Microsoft.EntityFrameworkCore;

using Mediator;
using Spectre.Console;

using ApiTag = Beatport2Rss.Api.Domain.Tags.Tag;
using BuilderTag = Beatport2Rss.Builder.Domain.Tags.Tag;

namespace Beatport2Rss.Importer.Importers;

internal sealed class TagImporter(
    IQueryable<ApiTag> apiTagsAsQueryable,
    IQueryable<BuilderTag> builderTagsAsQueryable,
    IMediator mediator) :
    ImporterBase,
    IImporter
{
    public int ImportGroup => 1;

    public async Task ImportAsync(ImportContext context, CancellationToken cancellationToken = default)
    {
        var tagModels = await LoadAsync(context, cancellationToken);
        var slugs = await CreateAsync(context.DestinationUserId, tagModels, cancellationToken);
        await MonitorAsync(slugs, cancellationToken);
    }

    private async Task<IReadOnlyCollection<TagModel>> LoadAsync(
        ImportContext context,
        CancellationToken cancellationToken)
    {
        var tagModels = await LoadLegacyDataAsync<TagModel>(
            context.LegacyDatabaseConnectionString,
            commandText: "SELECT Name FROM Tags WHERE UserId = @userId",
            userId: context.SourceUserId,
            cancellationToken);
        var tagModelsMap = tagModels.ToDictionary(tagModel => TagName.Create(tagModel.Name));

        var existingTagNames = await apiTagsAsQueryable
            .Where(tag => tag.UserId == context.DestinationUserId)
            .Select(tag => tag.Name)
            .ToListAsync(cancellationToken);

        existingTagNames.ForEach(tagName => tagModelsMap.Remove(tagName));

        return tagModelsMap.Values.AsReadOnlyList();
    }

    private async Task<IReadOnlyCollection<Slug>> CreateAsync(
        UserId userId,
        IReadOnlyCollection<TagModel> tagModels,
        CancellationToken cancellationToken)
    {
        var slugs = new HashSet<Slug>();
        foreach (var tagModel in tagModels)
        {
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
            var tagIds = await apiTagsAsQueryable
                .Where(tag => slugs.Contains(tag.Slug))
                .Select(tag => tag.Id)
                .ToListAsync(timeoutToken);

            if (tagIds.Count == slugs.Count)
            {
                var builderTagsCount = await builderTagsAsQueryable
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

    private sealed record TagModel(string Name);
}