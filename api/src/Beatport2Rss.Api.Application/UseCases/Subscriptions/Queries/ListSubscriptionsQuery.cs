using System.Buffers.Text;
using System.Text.Json;

using Beatport2Rss.Api.Application.Interfaces.Messages;
using Beatport2Rss.Common.Beatport.Interfaces;
using Beatport2Rss.Common.Beatport.Models;
using Beatport2Rss.Common.Domain.Beatport;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.FluentResults.Extensions;

using FluentResults;
using FluentValidation;

using Mediator;

namespace Beatport2Rss.Api.Application.UseCases.Subscriptions.Queries;

public sealed record ListSubscriptionsQuery(UserId UserId, string Search, SubscriptionType? Type, string? Next) :
    IQuery<Result<SubscriptionSearchPage>>, IRequireValidation, IRequireUser;

public sealed record SubscriptionSearchHit(string DisplayName, SubscriptionType Type, BeatportId BeatportId);

public sealed record SubscriptionSearchPage(IReadOnlyList<SubscriptionSearchHit> Items, string? Next);

public sealed class BeatportSearchError() : Error("Beatport search is temporarily unavailable.");

internal sealed class ListSubscriptionsQueryValidator : AbstractValidator<ListSubscriptionsQuery>
{
    public ListSubscriptionsQueryValidator()
    {
        RuleFor(query => query.Search).NotEmpty();
        RuleFor(query => query.Type).IsInEnum();
    }
}

internal sealed class ListSubscriptionsQueryHandler(IBeatportClient client) :
    IQueryHandler<ListSubscriptionsQuery, Result<SubscriptionSearchPage>>
{
    private const int PageSize = 20;
    private const int BeatportPageSize = 25;
    private static readonly string[] InvalidCursorMessages = ["Use a cursor from the same search and type."];

    public async ValueTask<Result<SubscriptionSearchPage>> Handle(
        ListSubscriptionsQuery query,
        CancellationToken cancellationToken)
    {
        var search = query.Search.Trim();
        var cursor = query.Next is null
            ? new SearchCursor(
                search,
                query.Type,
                query.Type == SubscriptionType.Label ? null : 0,
                query.Type == SubscriptionType.Artist ? null : 0)
            : Decode(query.Next);

        if (cursor is null || cursor.Search != search || cursor.Type != query.Type ||
            cursor.Artists is < 0 or > int.MaxValue - PageSize ||
            cursor.Labels is < 0 or > int.MaxValue - PageSize ||
            (cursor.Artists is null && cursor.Labels is null) ||
            (query.Type == SubscriptionType.Artist && cursor.Labels is not null) ||
            (query.Type == SubscriptionType.Label && cursor.Artists is not null))
        {
            var errors = new Dictionary<string, object> { ["next"] = InvalidCursorMessages };
            return Result.Fail(Result.Validation("Invalid search cursor.", errors));
        }

        var artistTask = ReadAsync(SubscriptionType.Artist, search, cursor.Artists, cancellationToken);
        var labelTask = ReadAsync(SubscriptionType.Label, search, cursor.Labels, cancellationToken);
        await Task.WhenAll(artistTask, labelTask);
        cancellationToken.ThrowIfCancellationRequested();

        var artists = await artistTask;
        var labels = await labelTask;
        if (artists.IsFailed || labels.IsFailed)
        {
            return Result.Fail(new BeatportSearchError());
        }

        var artistCount = Math.Min(artists.Value.Count, PageSize - Math.Min(labels.Value.Count, PageSize / 2));
        var labelCount = Math.Min(labels.Value.Count, PageSize - artistCount);
        var items = artists.Value.Take(artistCount).Select(hit => ToResult(hit, SubscriptionType.Artist))
            .Concat(labels.Value.Take(labelCount).Select(hit => ToResult(hit, SubscriptionType.Label)))
            .ToArray();

        var next = cursor with
        {
            Artists = artists.Value.Count > artistCount ? cursor.Artists + artistCount : null,
            Labels = labels.Value.Count > labelCount ? cursor.Labels + labelCount : null,
        };

        var nextCursor = next.Artists is null && next.Labels is null
            ? null
            : Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(next));
        return new SubscriptionSearchPage(items, nextCursor);
    }

    private static SubscriptionSearchHit ToResult(BeatportSearchHit hit, SubscriptionType type) =>
        new(hit.Name, type, BeatportId.Create(hit.Id));

    private static SearchCursor? Decode(string cursor)
    {
        try
        {
            return JsonSerializer.Deserialize<SearchCursor>(Base64Url.DecodeFromChars(cursor));
        }
        catch (Exception exception) when (exception is JsonException or FormatException)
        {
            return null;
        }
    }

    private async Task<Result<IReadOnlyList<BeatportSearchHit>>> ReadAsync(
        SubscriptionType type,
        string search,
        int? position,
        CancellationToken cancellationToken)
    {
        List<BeatportSearchHit> hits = [];
        if (position is not int offset)
        {
            return Result.Ok<IReadOnlyList<BeatportSearchHit>>(hits);
        }

        // Read one extra hit to decide whether this stream can continue.
        var page = (offset / BeatportPageSize) + 1;
        var skip = offset % BeatportPageSize;
        while (hits.Count <= PageSize)
        {
            var response = await client.SearchAsync(type, search, page, BeatportPageSize, cancellationToken);
            if (response.IsFailed)
            {
                return Result.Fail(response);
            }

            hits.AddRange(response.Value.Skip(skip).Take(PageSize + 1 - hits.Count));
            if (response.Value.Count < BeatportPageSize)
            {
                break;
            }

            page++;
            skip = 0;
        }

        return Result.Ok<IReadOnlyList<BeatportSearchHit>>(hits);
    }

    private sealed record SearchCursor(string Search, SubscriptionType? Type, int? Artists, int? Labels);
}
