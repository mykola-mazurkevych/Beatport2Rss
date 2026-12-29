using Beatport2Rss.Api.Application.Dtos.Tags;
using Beatport2Rss.Api.Application.Interfaces.Messages;
using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.Interfaces.Querying.Search;
using Beatport2Rss.Api.Application.ReadModels.Tags;
using Beatport2Rss.Common.Domain.Tags;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.Pagination.Interfaces;
using Beatport2Rss.Common.Pagination.Models;

using FluentResults;

using FluentValidation;

using Mediator;

namespace Beatport2Rss.Api.Application.UseCases.Tags.Queries;

public sealed record ListTagsQuery(
    UserId UserId,
    CursorPaginationParameters Pagination,
    string? Search = null) :
    IQuery<Result<CursorPage<TagPaginableDto>>>, IRequireValidation, IRequireUser;

internal sealed class ListTagsQueryValidator :
    AbstractValidator<ListTagsQuery>
{
    // public ListTagsQueryValidator(ICursorEncoder cursorEncoder)
    // {
    //     RuleFor(q => q.Size).GreaterThan(0).When(q => q.Size.HasValue);
    //     RuleFor(q => q.Next).Must(next => cursorEncoder.TryDecode<TagId>(next, out var _));
    //     RuleFor(q => q.Previous).Must(previous => cursorEncoder.TryDecode<TagId>(previous, out var _));
    // }
}

internal sealed class ListTagsQueryHandler(
    ITagQueryRepository tagQueryRepository,
    ISearchBuilder searchBuilder,
    ICursorPageBuilder pageBuilder) :
    IQueryHandler<ListTagsQuery, Result<CursorPage<TagPaginableDto>>>
{
    public async ValueTask<Result<CursorPage<TagPaginableDto>>> Handle(
        ListTagsQuery query,
        CancellationToken cancellationToken)
    {
        var tags = tagQueryRepository.GetTagPaginableReadModelsAsQueryable(query.UserId);
        var matches = searchBuilder.Apply(tags, query.Search, tag => tag.Name);
        var page = await pageBuilder.BuildAsync<TagPaginableReadModel, TagId>(
            matches,
            query.Pagination,
            cancellationToken);

        var tagPaginableDtos = page.Dtos
            .Select(tagPaginableReadModel => new TagPaginableDto(
                tagPaginableReadModel.Id,
                tagPaginableReadModel.Name,
                tagPaginableReadModel.Slug,
                tagPaginableReadModel.CreatedAt))
            .ToList();

        return new CursorPage<TagPaginableDto>(tagPaginableDtos, page.Info);
    }
}
