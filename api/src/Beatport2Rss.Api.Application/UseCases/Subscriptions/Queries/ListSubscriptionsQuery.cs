using Beatport2Rss.Api.Application.Dtos.Subscriptions;
using Beatport2Rss.Api.Application.Interfaces.Messages;
using Beatport2Rss.Common.Beatport.Interfaces;
using Beatport2Rss.Common.Beatport.Interfaces.Models;
using Beatport2Rss.Common.Beatport.Models;
using Beatport2Rss.Common.Domain.Beatport;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.FluentResults.Extensions;
using Beatport2Rss.Common.Pagination.Models;

using FluentResults;
using FluentValidation;

using Mediator;

namespace Beatport2Rss.Api.Application.UseCases.Subscriptions.Queries;

public sealed record ListSubscriptionsQuery(
    UserId UserId,
    OffsetPaginationParameters Pagination,
    SubscriptionType Type,
    string? Search) :
    IQuery<Result<OffsetPage<SubscriptionPaginableDto>>>, IRequireValidation, IRequireUser;

internal sealed class ListSubscriptionsQueryValidator : AbstractValidator<ListSubscriptionsQuery>
{
    public ListSubscriptionsQueryValidator()
    {
        RuleFor(query => query.Type).IsInEnum();
    }
}

internal sealed class ListSubscriptionsQueryHandler(IBeatportClient client) :
    IQueryHandler<ListSubscriptionsQuery, Result<OffsetPage<SubscriptionPaginableDto>>>
{
    public async ValueTask<Result<OffsetPage<SubscriptionPaginableDto>>> Handle(
        ListSubscriptionsQuery query,
        CancellationToken cancellationToken)
    {
        var parameters = new Dictionary<string, string?> { ["name"] = query.Search?.Trim() };
        var searchResult = query.Type switch
        {
            SubscriptionType.Artist => await client.SearchAsync<BeatportArtistDto>(query.Pagination.PageNumber, query.Pagination.Size, parameters, cancellationToken),
            SubscriptionType.Label => await client.SearchAsync<BeatportLabelDto>(query.Pagination.PageNumber, query.Pagination.Size, parameters, cancellationToken),
            _ => throw new NotSupportedException($"Subscription type {query.Type} is not supported"),
        };
        if (searchResult.IsFailed)
        {
            return Result.BadGateway("Beatport search is temporarily unavailable.");
        }

        (IReadOnlyCollection<IBeatportDto> dtos, int total) = searchResult.Value;
        var items = dtos.Select(dto => new SubscriptionPaginableDto(dto.Name, query.Type, BeatportId.Create(dto.Id))).ToList();
        var info = new OffsetPageInfo(query.Pagination.PageNumber, query.Pagination.Size, ItemsCount: items.Count, TotalItemsCount: total);
        return new OffsetPage<SubscriptionPaginableDto>(items, info);
    }
}
