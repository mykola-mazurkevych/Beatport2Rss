using System.Buffers.Text;
using System.Text.Json;

using Beatport2Rss.Api.Application.Dtos.Subscriptions;
using Beatport2Rss.Api.Application.Interfaces.Messages;
using Beatport2Rss.Common.Beatport.Interfaces;
using Beatport2Rss.Common.Beatport.Models;
using Beatport2Rss.Common.Domain.Beatport;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.FluentResults.Errors;
using Beatport2Rss.Common.Pagination.Models;

using FluentResults;
using FluentValidation;

using Mediator;

namespace Beatport2Rss.Api.Application.UseCases.Subscriptions.Queries;

public sealed record ListSubscriptionsQuery(
    UserId UserId,
    PaginationQuery Pagination,
    SubscriptionType Type,
    string? Search) :
    IQuery<Result<Page<SubscriptionPaginableDto>>>, IRequireValidation, IRequireUser;

internal sealed class ListSubscriptionsQueryValidator : AbstractValidator<ListSubscriptionsQuery>
{
    public ListSubscriptionsQueryValidator()
    {
        RuleFor(query => query.Search).NotEmpty();
        RuleFor(query => query.Type).IsInEnum();
        RuleFor(query => query).Custom(ValidatePagination);
    }

    private static void ValidatePagination(ListSubscriptionsQuery query, ValidationContext<ListSubscriptionsQuery> context)
    {
        var (requestedSize, next, previous) = query.Pagination;
        var size = requestedSize ?? SearchCursor.DefaultSize;
        if (size is < 1 or > 100)
        {
            context.AddFailure("size", "Use a page size from 1 to 100.");
            return;
        }

        var token = next ?? previous;
        if (token is null)
        {
            return;
        }

        var cursor = SearchCursor.Decode(token);
        if ((next is not null && previous is not null) ||
            cursor is null || cursor.Search != query.Search?.Trim() ||
            cursor.Type != query.Type || cursor.Size != size || cursor.Page < 1)
        {
            context.AddFailure(next is not null ? "next" : "previous", "Use one cursor from the same search, filter, and size.");
        }
    }
}

internal sealed class ListSubscriptionsQueryHandler(IBeatportClient client) :
    IQueryHandler<ListSubscriptionsQuery, Result<Page<SubscriptionPaginableDto>>>
{
    public async ValueTask<Result<Page<SubscriptionPaginableDto>>> Handle(
        ListSubscriptionsQuery query,
        CancellationToken cancellationToken)
    {
        var (requestedSize, next, previous) = query.Pagination;
        var size = requestedSize ?? SearchCursor.DefaultSize;
        var search = query.Search?.Trim();
        var token = next ?? previous;
        var cursor = token is null ? new SearchCursor(search, query.Type, size, 1) : SearchCursor.Decode(token)!;

        var parameters = new Dictionary<string, string?> { ["name"] = search };
        var result = query.Type == SubscriptionType.Artist
            ? await client.SearchAsync<BeatportArtistDto>(cursor.Page, size, parameters, cancellationToken)
            : await client.SearchAsync<BeatportLabelDto>(cursor.Page, size, parameters, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (result.IsFailed)
        {
            return Result.Fail(new BadGatewayError("Beatport search is temporarily unavailable."));
        }

        var (hits, total) = result.Value;
        var offset = (cursor.Page - 1L) * size;
        var items = hits.Select(hit => new SubscriptionPaginableDto(hit.Name, query.Type, BeatportId.Create(hit.Id))).ToArray();
        var info = new PageInfo(
            size,
            items.Length,
            total,
            offset + size < total ? (cursor with { Page = cursor.Page + 1 }).Encode() : null,
            cursor.Page > 1 ? (cursor with { Page = cursor.Page - 1 }).Encode() : null);
        return new Page<SubscriptionPaginableDto>(items, info);
    }
}

file sealed record SearchCursor(string? Search, SubscriptionType? Type, int Size, int Page)
{
    public const int DefaultSize = 20;

    public static SearchCursor? Decode(string cursor)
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

    public string Encode() =>
        Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(this));
}
