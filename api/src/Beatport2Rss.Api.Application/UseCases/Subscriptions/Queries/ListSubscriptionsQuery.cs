using System.Buffers.Text;
using System.Globalization;
using System.Text.Json;

using Beatport2Rss.Api.Application.Dtos.Subscriptions;
using Beatport2Rss.Api.Application.Interfaces.Messages;
using Beatport2Rss.Common.Beatport.Interfaces;
using Beatport2Rss.Common.Beatport.Models;
using Beatport2Rss.Common.Domain.Beatport;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.FluentResults.Errors;
using Beatport2Rss.Common.FluentResults.Extensions;
using Beatport2Rss.Common.Pagination.Models;

using FluentResults;
using FluentValidation;

using Mediator;

namespace Beatport2Rss.Api.Application.UseCases.Subscriptions.Queries;

public sealed record ListSubscriptionsQuery(
    UserId UserId,
    PaginationQuery Pagination,
    string? Search,
    SubscriptionType? Type) :
    IQuery<Result<Page<SubscriptionPaginableDto>>>, IRequireValidation, IRequireUser;

internal sealed class ListSubscriptionsQueryValidator : AbstractValidator<ListSubscriptionsQuery>
{
    public ListSubscriptionsQueryValidator()
    {
        RuleFor(query => query.Search).NotEmpty();
        RuleFor(query => query.Type).IsInEnum();
    }
}

internal sealed class ListSubscriptionsQueryHandler(IBeatportClient client) :
    IQueryHandler<ListSubscriptionsQuery, Result<Page<SubscriptionPaginableDto>>>
{
    private const int DefaultSize = 20;
    private const int MaximumSize = 100;
    private const int BeatportPageSize = 25;
    private static readonly Page<BeatportNamedDto> EmptySearch = new([], PageInfo.Empty(BeatportPageSize));
    private static readonly string[] InvalidSizeMessages = ["Use a page size from 1 to 100."];
    private static readonly string[] InvalidCursorMessages = ["Use one cursor from the same search, filter, and size."];

    public async ValueTask<Result<Page<SubscriptionPaginableDto>>> Handle(
        ListSubscriptionsQuery query,
        CancellationToken cancellationToken)
    {
        var (requestedSize, next, previous) = query.Pagination;
        var size = requestedSize ?? DefaultSize;
        if (size is < 1 or > MaximumSize)
        {
            return InvalidPagination("size", InvalidSizeMessages);
        }

        var search = query.Search?.Trim();
        var cursorKey = next is null && previous is not null ? "previous" : "next";
        var token = next ?? previous;
        var cursor = token is null ? new SearchCursor(search, query.Type, size, 1) : Decode(token);
        if ((next is not null && previous is not null) ||
            cursor is null || cursor.Search != search || cursor.Type != query.Type || cursor.Size != size || cursor.Page < 1)
        {
            return InvalidPagination(cursorKey, InvalidCursorMessages);
        }

        var firstArtistsTask = LoadFirstPageAsync(SubscriptionType.Artist, query.Type, search, cancellationToken);
        var firstLabelsTask = LoadFirstPageAsync(SubscriptionType.Label, query.Type, search, cancellationToken);
        await Task.WhenAll(firstArtistsTask, firstLabelsTask);
        cancellationToken.ThrowIfCancellationRequested();
        var firstArtists = await firstArtistsTask;
        var firstLabels = await firstLabelsTask;
        if (firstArtists.IsFailed || firstLabels.IsFailed)
        {
            return UpstreamFailure();
        }

        var artistTotal = firstArtists.Value.Info.TotalItemsCount;
        var labelTotal = firstLabels.Value.Info.TotalItemsCount;
        var total = (long)artistTotal + labelTotal;
        if (total > int.MaxValue)
        {
            return UpstreamFailure();
        }

        var offset = (cursor.Page - 1L) * size;
        if (cursor.Page > 1 && offset >= total)
        {
            return InvalidPagination(cursorKey, InvalidCursorMessages);
        }

        var end = Math.Min(offset + size, total);
        var artistStart = ArtistOffset(cursor.Page - 1, offset, size, artistTotal, labelTotal);
        var artistEnd = ArtistOffset(cursor.Page, end, size, artistTotal, labelTotal);
        var artistTask = ReadHitsAsync(SubscriptionType.Artist, search, artistStart, artistEnd, firstArtists.Value, cancellationToken);
        var labelTask = ReadHitsAsync(SubscriptionType.Label, search, (int)offset - artistStart, (int)end - artistEnd, firstLabels.Value, cancellationToken);
        await Task.WhenAll(artistTask, labelTask);
        cancellationToken.ThrowIfCancellationRequested();
        var artists = await artistTask;
        var labels = await labelTask;
        if (artists.IsFailed || labels.IsFailed)
        {
            return UpstreamFailure();
        }

        var items = artists.Value.Concat(labels.Value).ToArray();
        var info = new PageInfo(
            size,
            items.Length,
            (int)total,
            end < total ? Encode(cursor with { Page = cursor.Page + 1 }) : null,
            cursor.Page > 1 ? Encode(cursor with { Page = cursor.Page - 1 }) : null);
        return new Page<SubscriptionPaginableDto>(items, info);
    }

    private static int ArtistOffset(int pages, long offset, int size, int artists, int labels) =>
        // Clamp the balanced allocation to the results available in each stream.
        (int)Math.Clamp((long)pages * ((size + 1) / 2), Math.Max(0, offset - labels), Math.Min(offset, artists));

    private static Result InvalidPagination(string key, string[] messages) =>
        Result.Validation("Invalid search pagination.", new Dictionary<string, object> { [key] = messages });

    private static Result UpstreamFailure() =>
        Result.Fail(new BadGatewayError("Beatport search is temporarily unavailable."));

    private static string Encode(SearchCursor cursor) =>
        Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(cursor));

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

    private Task<Result<Page<BeatportNamedDto>>> LoadFirstPageAsync(
        SubscriptionType type,
        SubscriptionType? filter,
        string? search,
        CancellationToken cancellationToken) =>
        filter is null || filter == type
            ? SearchAsync(type, search, 1, cancellationToken)
            : Task.FromResult(Result.Ok(EmptySearch));

    private Task<Result<Page<BeatportNamedDto>>> SearchAsync(
        SubscriptionType type,
        string? search,
        int page,
        CancellationToken cancellationToken)
    {
        var parameters = new Dictionary<string, string?>
        {
            ["q"] = search,
            ["page"] = page.ToString(CultureInfo.InvariantCulture),
            ["per_page"] = BeatportPageSize.ToString(CultureInfo.InvariantCulture),
        };

        return type == SubscriptionType.Artist
            ? client.SearchAsync<BeatportArtistDto>(parameters, cancellationToken)
            : client.SearchAsync<BeatportLabelDto>(parameters, cancellationToken);
    }

    private async Task<Result<IReadOnlyList<SubscriptionPaginableDto>>> ReadHitsAsync(
        SubscriptionType type,
        string? search,
        int start,
        int end,
        Page<BeatportNamedDto> firstPage,
        CancellationToken cancellationToken)
    {
        List<SubscriptionPaginableDto> hits = [];
        while (start < end)
        {
            var page = (start / BeatportPageSize) + 1;
            var skip = start % BeatportPageSize;
            var response = page == 1
                ? Result.Ok(firstPage)
                : await SearchAsync(type, search, page, cancellationToken);
            if (response.IsFailed)
            {
                return Result.Fail(response);
            }

            if (response.Value.Info.TotalItemsCount != firstPage.Info.TotalItemsCount)
            {
                return Result.Fail("Beatport results changed during pagination.");
            }

            var available = response.Value.Info.ItemsCount - skip;
            if (available <= 0)
            {
                return Result.Fail("Beatport results changed during pagination.");
            }

            var count = Math.Min(available, end - start);
            hits.AddRange(response.Value.Dtos.Skip(skip).Take(count)
                .Select(hit => new SubscriptionPaginableDto(hit.Name, type, BeatportId.Create(hit.Id))));
            start += count;
            if (start < end && response.Value.Info.Next is null)
            {
                return Result.Fail("Beatport results changed during pagination.");
            }
        }

        return Result.Ok<IReadOnlyList<SubscriptionPaginableDto>>(hits);
    }

    private sealed record SearchCursor(string? Search, SubscriptionType? Type, int Size, int Page);
}
