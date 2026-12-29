using Beatport2Rss.Api.Application.Dtos.Feeds;
using Beatport2Rss.Api.Application.Interfaces.Messages;
using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.ReadModels.Feeds;
using Beatport2Rss.Common.Domain.Feeds;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.Pagination.Interfaces;
using Beatport2Rss.Common.Pagination.Models;

using FluentResults;

using FluentValidation;

using Mediator;

namespace Beatport2Rss.Api.Application.UseCases.Feeds.Queries;

public sealed record ListFeedsQuery(
    UserId UserId,
    CursorPaginationParameters Pagination) :
    IQuery<Result<CursorPage<FeedPaginableDto>>>, IRequireValidation, IRequireUser;

internal sealed class ListFeedsQueryValidator :
    AbstractValidator<ListFeedsQuery>
{
    // public ListFeedsQueryValidator(ICursorEncoder cursorEncoder)
    // {
    //     RuleFor(q => q.Size).GreaterThan(0).When(q => q.Size.HasValue);
    //     RuleFor(q => q.Next).Must(next => cursorEncoder.TryDecode<FeedId>(next, out var _));
    //     RuleFor(q => q.Previous).Must(previous => cursorEncoder.TryDecode<FeedId>(previous, out var _));
    // }
}

internal sealed class ListFeedsQueryHandler(
    IFeedQueryRepository feedQueryRepository,
    ICursorPageBuilder pageBuilder) :
    IQueryHandler<ListFeedsQuery, Result<CursorPage<FeedPaginableDto>>>
{
    public async ValueTask<Result<CursorPage<FeedPaginableDto>>> Handle(
        ListFeedsQuery query,
        CancellationToken cancellationToken)
    {
        var page = await pageBuilder.BuildAsync<FeedPaginableReadModel, FeedId>(
            feedQueryRepository.GetFeedPaginableReadModelsAsQueryable(query.UserId),
            query.Pagination,
            cancellationToken);

        var feedPaginableDtos = page.Dtos
            .Select(feedPaginableReadModel => new FeedPaginableDto(
                feedPaginableReadModel.Id,
                feedPaginableReadModel.Name,
                feedPaginableReadModel.Slug,
                feedPaginableReadModel.AuthorName,
                feedPaginableReadModel.IsActive,
                feedPaginableReadModel.CreatedAt,
                feedPaginableReadModel.SubscriptionsCount))
            .ToList();

        return new CursorPage<FeedPaginableDto>(feedPaginableDtos, page.Info);
    }
}
