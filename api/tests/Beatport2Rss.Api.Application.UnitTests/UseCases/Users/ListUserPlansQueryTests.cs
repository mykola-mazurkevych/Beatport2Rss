using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.ReadModels.Users;
using Beatport2Rss.Api.Application.UseCases.Users.Queries;
using Beatport2Rss.Api.Domain.UserPlans;
using Moq;
using Xunit;

namespace Beatport2Rss.Api.Application.UnitTests.UseCases.Users;

public sealed class ListUserPlansQueryTests
{
    [Fact]
    public async Task List_ReturnsAllPlansIncludingHidden()
    {
        var token = TestContext.Current.CancellationToken;
        IReadOnlyList<UserPlanReadModel> expected =
        [
            new(UserPlanIds.Demo, "Demo", 1, 2, false),
            new(UserPlanIds.HiddenUnlimited, "Hidden", null, null, true),
        ];
        var plans = new Mock<IUserPlanQueryRepository>(MockBehavior.Strict);
        plans.Setup(repository => repository.ListAsync(token)).ReturnsAsync(expected);
        var handler = new ListUserPlansQueryHandler(plans.Object);

        var result = await handler.Handle(new ListUserPlansQuery(), token);

        Assert.True(result.IsSuccess);
        Assert.Same(expected, result.Value);
        plans.Verify(repository => repository.ListAsync(token), Times.Once);
    }
}
