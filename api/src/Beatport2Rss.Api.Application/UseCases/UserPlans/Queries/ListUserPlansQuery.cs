using Beatport2Rss.Api.Application.Dtos.UserPlans;
using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.Interfaces.Querying.Paging;
using Beatport2Rss.Api.Application.Querying.Paging;
using Beatport2Rss.Api.Application.ReadModels.UserPlans;
using Beatport2Rss.Api.Domain.UserPlans;

using FluentResults;

using Mediator;

namespace Beatport2Rss.Api.Application.UseCases.UserPlans.Queries;

public sealed record ListUserPlansQuery(Pagination Pagination) :
    IQuery<Result<Page<UserPlanPaginableDto>>>;

internal sealed class ListUserPlansQueryHandler(
    IUserPlanQueryRepository userPlanQueryRepository,
    IPageBuilder pageBuilder) :
    IQueryHandler<ListUserPlansQuery, Result<Page<UserPlanPaginableDto>>>
{
    public async ValueTask<Result<Page<UserPlanPaginableDto>>> Handle(
        ListUserPlansQuery query,
        CancellationToken cancellationToken)
    {
        var page = await pageBuilder.BuildAsync<UserPlanReadModel, UserPlanId>(
            userPlanQueryRepository.GetVisibleUserPlansAsQueryable(),
            query.Pagination,
            cancellationToken);
        var dtos = page.Dtos
            .Select(plan =>
                new UserPlanPaginableDto(
                    plan.Id,
                    plan.Name,
                    plan.MaxFeedsPerUser,
                    plan.MaxSubscriptionsPerFeed))
            .ToList();

        return new Page<UserPlanPaginableDto>(dtos, page.Info);
    }
}
