using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Domain.UserPlans;
using FluentResults;
using Mediator;

namespace Beatport2Rss.Api.Application.UseCases.Users.Queries;

public sealed record ListUserPlansQuery : IQuery<Result<IReadOnlyList<UserPlan>>>;

internal sealed class ListUserPlansQueryHandler(IUserPlanRepository plans) :
    IQueryHandler<ListUserPlansQuery, Result<IReadOnlyList<UserPlan>>>
{
    public async ValueTask<Result<IReadOnlyList<UserPlan>>> Handle(ListUserPlansQuery query, CancellationToken cancellationToken) =>
        Result.Ok(await plans.ListAsync(cancellationToken));
}
