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
    string? FilterRequest) :
    IQuery<Result<Page<SubscriptionPaginableDto>>>, IRequireValidation, IRequireUser;

internal sealed class ListSubscriptionsQueryValidator : AbstractValidator<ListSubscriptionsQuery>
{
    public ListSubscriptionsQueryValidator()
    {
        RuleFor(query => query.Search).NotEmpty();
        RuleFor(query => query.FilterRequest)
            .Must(filter => string.Equals(filter, nameof(SubscriptionType.Artist), StringComparison.OrdinalIgnoreCase) ||
                string.Equals(filter, nameof(SubscriptionType.Label), StringComparison.OrdinalIgnoreCase))
            .WithMessage("Use artist or label.")
            .OverridePropertyName("filterRequest");
    }
}

internal sealed class ListSubscriptionsQueryHandler(IBeatportClient client) :
    IQueryHandler<ListSubscriptionsQuery, Result<Page<SubscriptionPaginableDto>>>
{
    private const int DefaultSize = 20;
    private const int MaximumSize = 100;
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

        var type = Enum.Parse<SubscriptionType>(query.FilterRequest!, ignoreCase: true);
        var search = query.Search?.Trim();
        var cursorKey = next is null && previous is not null ? "previous" : "next";
        var token = next ?? previous;
        var cursor = token is null ? new SearchCursor(search, type, size, 1) : Decode(token);
        if ((next is not null && previous is not null) ||
            cursor is null || cursor.Search != search || cursor.Type != type || cursor.Size != size || cursor.Page < 1)
        {
            return InvalidPagination(cursorKey, InvalidCursorMessages);
        }

        var parameters = new Dictionary<string, string?> { ["name"] = search };
        var result = type == SubscriptionType.Artist
            ? await client.SearchAsync<BeatportArtistDto>(cursor.Page, size, parameters, cancellationToken)
            : await client.SearchAsync<BeatportLabelDto>(cursor.Page, size, parameters, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (result.IsFailed)
        {
            return Result.Fail(new BadGatewayError("Beatport search is temporarily unavailable."));
        }

        var (hits, total) = result.Value;
        var offset = (cursor.Page - 1L) * size;
        if (cursor.Page > 1 && offset >= total)
        {
            return InvalidPagination(cursorKey, InvalidCursorMessages);
        }

        var items = hits.Select(hit => new SubscriptionPaginableDto(hit.Name, type, BeatportId.Create(hit.Id))).ToArray();
        var info = new PageInfo(
            size,
            items.Length,
            total,
            offset + size < total ? Encode(cursor with { Page = cursor.Page + 1 }) : null,
            cursor.Page > 1 ? Encode(cursor with { Page = cursor.Page - 1 }) : null);
        return new Page<SubscriptionPaginableDto>(items, info);
    }

    private static Result InvalidPagination(string key, string[] messages) =>
        Result.Validation("Invalid search pagination.", new Dictionary<string, object> { [key] = messages });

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

    private sealed record SearchCursor(string? Search, SubscriptionType? Type, int Size, int Page);
}
