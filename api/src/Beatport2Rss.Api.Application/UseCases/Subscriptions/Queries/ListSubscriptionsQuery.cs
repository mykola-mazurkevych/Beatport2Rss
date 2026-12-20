using System.Buffers.Text;
using System.Text.Json;

using Beatport2Rss.Api.Application.Interfaces.Messages;
using Beatport2Rss.Api.Application.Interfaces.Services.Misc;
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

public sealed record ListSubscriptionsQuery(
    UserId UserId,
    string Search,
    string? Type,
    string? Next) :
    IQuery<Result<SubscriptionSearchPage>>, IRequireValidation, IRequireUser;

public sealed record SubscriptionSearchHit(string DisplayName, SubscriptionType Type, BeatportId BeatportId);

public sealed record SubscriptionSearchPage(IReadOnlyList<SubscriptionSearchHit> Items, string? Next);

public sealed class BeatportSearchError() : Error("Beatport search is temporarily unavailable.");

internal sealed class ListSubscriptionsQueryValidator : AbstractValidator<ListSubscriptionsQuery>
{
    public ListSubscriptionsQueryValidator()
    {
        RuleFor(query => query.Search).NotEmpty();
    }
}

internal sealed class ListSubscriptionsQueryHandler(
    IBeatportClient client,
    ISubscriptionSearchCursorProtector cursorProtector) :
    IQueryHandler<ListSubscriptionsQuery, Result<SubscriptionSearchPage>>
{
    private const int PageSize = 20;
    private const int BeatportPageSize = 25;
    private static readonly string[] InvalidCursorMessages = ["Use a cursor from the same search and type."];
    private static readonly string[] InvalidTypeMessages = ["Use artist or label."];

    public async ValueTask<Result<SubscriptionSearchPage>> Handle(
        ListSubscriptionsQuery query,
        CancellationToken cancellationToken)
    {
        SubscriptionType? type;
        switch (query.Type)
        {
            case null:
                type = null;
                break;
            case string name when name.Equals(nameof(SubscriptionType.Artist), StringComparison.OrdinalIgnoreCase):
                type = SubscriptionType.Artist;
                break;
            case string name when name.Equals(nameof(SubscriptionType.Label), StringComparison.OrdinalIgnoreCase):
                type = SubscriptionType.Label;
                break;
            default:
                return Result.Fail(Result.Validation(
                    "Invalid subscription type.",
                    new Dictionary<string, object> { ["type"] = InvalidTypeMessages }));
        }

        var search = query.Search.Trim();
        var cursor = query.Next is null
            ? new SearchCursor(
                search,
                type,
                type == SubscriptionType.Label ? null : 0,
                type == SubscriptionType.Artist ? null : 0)
            : Decode(cursorProtector.Unprotect(query.Next));

        if (cursor is null || cursor.Search != search || cursor.Type != type ||
            cursor.ArtistOffset is < 0 or > int.MaxValue - PageSize ||
            cursor.LabelOffset is < 0 or > int.MaxValue - PageSize ||
            (cursor.ArtistOffset is null && cursor.LabelOffset is null) ||
            (type == SubscriptionType.Artist && cursor.LabelOffset is not null) ||
            (type == SubscriptionType.Label && cursor.ArtistOffset is not null))
        {
            var errors = new Dictionary<string, object> { ["next"] = InvalidCursorMessages };
            return Result.Fail(Result.Validation("Invalid search cursor.", errors));
        }

        var artistTask = ReadAsync(SubscriptionType.Artist, search, cursor.ArtistOffset, cancellationToken);
        var labelTask = ReadAsync(SubscriptionType.Label, search, cursor.LabelOffset, cancellationToken);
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
            ArtistOffset = artists.Value.Count > artistCount ? cursor.ArtistOffset + artistCount : null,
            LabelOffset = labels.Value.Count > labelCount ? cursor.LabelOffset + labelCount : null,
        };

        var nextCursor = next.ArtistOffset is null && next.LabelOffset is null
            ? null
            : cursorProtector.Protect(Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(next)));
        return new SubscriptionSearchPage(items, nextCursor);
    }

    private static SubscriptionSearchHit ToResult(BeatportSearchHit hit, SubscriptionType type) =>
        new(hit.Name, type, BeatportId.Create(hit.Id));

    private static SearchCursor? Decode(string? cursor)
    {
        if (cursor is null)
        {
            return null;
        }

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
        if (position is not { } offset)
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

            hits.AddRange(response.Value.Items.Skip(skip).Take(PageSize + 1 - hits.Count));
            if (!response.Value.HasNext)
            {
                break;
            }

            page++;
            skip = 0;
        }

        return Result.Ok<IReadOnlyList<BeatportSearchHit>>(hits);
    }

    private sealed record SearchCursor(string Search, SubscriptionType? Type, int? ArtistOffset, int? LabelOffset);
}
