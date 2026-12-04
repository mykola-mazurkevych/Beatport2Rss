using Beatport2Rss.Api.Application.Dtos.UserPlans;
using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.Interfaces.Querying.Paging;
using Beatport2Rss.Api.Application.Querying.Paging;
using Beatport2Rss.Api.Application.ReadModels.UserPlans;
using Beatport2Rss.Api.Application.UseCases.UserPlans.Queries;
using Beatport2Rss.Api.Domain.UserPlans;
using Moq;
using Xunit;

namespace Beatport2Rss.Api.Application.UnitTests.UseCases.UserPlans.Queries;

public sealed class ListVisibleUserPlansQueryHandlerTests
{
    [Fact]
    public async Task Handle_MapsVisiblePlansToDtos()
    {
        var repository = new Mock<IUserPlanQueryRepository>();
        var cancellationToken = TestContext.Current.CancellationToken;
        var name = UserPlanName.Create("Demo");
        var plans = new[]
        {
            new UserPlanReadModel { Id = UserPlanIds.Demo, Name = name, MaxFeedsPerUser = 1, MaxSubscriptionsPerFeed = null, CreatedAt = DateTimeOffset.UtcNow }
        }.AsQueryable();
        var pagination = new Pagination(1, null, null);
        var info = new PageInfo(1, 1, 2, "next", null);
        repository.Setup(value => value.GetVisibleUserPlansAsQueryable()).Returns(plans);
        var pageBuilder = new Mock<IPageBuilder>();
        pageBuilder.Setup(value => value.BuildAsync<UserPlanReadModel, UserPlanId>(plans, pagination, cancellationToken))
            .ReturnsAsync(new Page<UserPlanReadModel>(plans, info));

        var result = await new ListUserPlansQueryHandler(repository.Object, pageBuilder.Object)
            .Handle(new ListUserPlansQuery(pagination), cancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Equal(new UserPlanPaginableDto(UserPlanIds.Demo, name, 1, null), Assert.Single(result.Value.Dtos));
        Assert.Equal(info, result.Value.Info);
    }

}
