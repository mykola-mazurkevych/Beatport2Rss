using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.ReadModels.Users;
using FluentResults;
using Mediator;

namespace Beatport2Rss.Api.Application.UseCases.Users.Queries;

public sealed record ListUserPlansQuery : IQuery<Result<IReadOnlyList<UserPlanReadModel>>>;

internal sealed class ListUserPlansQueryHandler(IUserPlanQueryRepository plans) :
    IQueryHandler<ListUserPlansQuery, Result<IReadOnlyList<UserPlanReadModel>>>
{
    public async ValueTask<Result<IReadOnlyList<UserPlanReadModel>>> Handle(ListUserPlansQuery query, CancellationToken cancellationToken) =>
        Result.Ok(await plans.ListAsync(cancellationToken));
}
