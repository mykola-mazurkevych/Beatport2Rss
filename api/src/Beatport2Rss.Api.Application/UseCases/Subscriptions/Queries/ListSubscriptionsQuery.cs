using System.Buffers.Text;
using System.Text.Json;

using Beatport2Rss.Api.Application.Dtos.Subscriptions;
using Beatport2Rss.Api.Application.Interfaces.Messages;
using Beatport2Rss.Common.Beatport.Interfaces;
using Beatport2Rss.Common.Beatport.Interfaces.Models;
using Beatport2Rss.Common.Beatport.Models;
using Beatport2Rss.Common.Domain.Beatport;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.FluentResults.Errors;
using Beatport2Rss.Common.Pagination.Models;

using FluentResults;
using FluentValidation;

using Mediator;

// TODO: Refactor all this
namespace Beatport2Rss.Api.Application.UseCases.Subscriptions.Queries;

public sealed record ListSubscriptionsQuery(
    UserId UserId,
    CursorPaginationParameters Pagination,
    SubscriptionType Type,
    string? Search) :
    IQuery<Result<CursorPage<SubscriptionPaginableDto>>>, IRequireValidation, IRequireUser;

internal sealed class ListSubscriptionsQueryValidator : AbstractValidator<ListSubscriptionsQuery>
{
    public ListSubscriptionsQueryValidator()
    {
        RuleFor(query => query.Type).IsInEnum();
    }
}

internal sealed class ListSubscriptionsQueryHandler(IBeatportClient client) :
    IQueryHandler<ListSubscriptionsQuery, Result<CursorPage<SubscriptionPaginableDto>>>
{
    private const int DefaultSize = 20;

    public async ValueTask<Result<CursorPage<SubscriptionPaginableDto>>> Handle(
        ListSubscriptionsQuery query,
        CancellationToken cancellationToken)
    {
        (int? requestedSize, string? next, string? previous) = query.Pagination;
        var size = Math.Clamp(requestedSize ?? DefaultSize, 1, 100);
        var search = query.Search?.Trim();
        var cursor = new SearchCursor(search, query.Type, size, SearchCursor.DecodePage(next ?? previous));

        var parameters = new Dictionary<string, string?> { ["name"] = search };
        var searchResult = query.Type switch
        {
            SubscriptionType.Artist => await client.SearchAsync<BeatportArtistDto>(cursor.Page, size, parameters, cancellationToken),
            SubscriptionType.Label => await client.SearchAsync<BeatportLabelDto>(cursor.Page, size, parameters, cancellationToken),
            _ => throw new NotSupportedException($"Subscription type {query.Type} is not supported"),
        };
        if (searchResult.IsFailed)
        {
            return Result.Fail(new BadGatewayError("Beatport search is temporarily unavailable."));
        }

        (IReadOnlyCollection<IBeatportDto> dtos, int total) = searchResult.Value;
        var offset = (cursor.Page - 1L) * size;
        var items = dtos.Select(dto => new SubscriptionPaginableDto(dto.Name, query.Type, BeatportId.Create(dto.Id))).ToList();
        var info = new CursorPageInfo(
            size,
            ItemsCount: items.Count,
            TotalItemsCount: total,
            Next: offset + size < total ? (cursor with { Page = cursor.Page + 1 }).Encode() : null,
            Previous: cursor.Page > 1 ? (cursor with { Page = cursor.Page - 1 }).Encode() : null);
        return new CursorPage<SubscriptionPaginableDto>(items, info);
    }
}

file sealed record SearchCursor(string? Search, SubscriptionType? Type, int Size, int Page)
{
    public static int DecodePage(string? cursor)
    {
        if (cursor is null)
        {
            return 1;
        }

        try
        {
            var decoded = JsonSerializer.Deserialize<SearchCursor>(Base64Url.DecodeFromChars(cursor));
            return Math.Max(1, decoded?.Page ?? 1);
        }
        catch (Exception exception) when (exception is JsonException or FormatException)
        {
            return 1;
        }
    }

    public string Encode() =>
        Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(this));
}
