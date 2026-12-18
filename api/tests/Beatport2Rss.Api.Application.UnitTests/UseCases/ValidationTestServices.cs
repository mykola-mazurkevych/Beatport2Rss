using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.ReadModels.Users;
using Beatport2Rss.Api.Domain.Users;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Users;

using Mediator;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Moq;

using Xunit;

namespace Beatport2Rss.Api.Application.UnitTests.UseCases;

internal static class ValidationTestServices
{
    public static async Task<TResult> SendCommand<TCommand, TResult>(TCommand command, TResult handlerResult)
        where TCommand : ICommand<TResult>
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var handler = new Mock<ICommandHandler<TCommand, TResult>>(MockBehavior.Strict);
        handler.Setup(value => value.Handle(command, cancellationToken))
            .Returns(new ValueTask<TResult>(handlerResult));
        await using var provider = Create(handler.Object);

        return await provider.GetRequiredService<IMediator>().Send(command, cancellationToken);
    }

    public static async Task<TResult> SendQuery<TQuery, TResult>(TQuery query, TResult handlerResult)
        where TQuery : IQuery<TResult>
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var handler = new Mock<IQueryHandler<TQuery, TResult>>(MockBehavior.Strict);
        handler.Setup(value => value.Handle(query, cancellationToken))
            .Returns(new ValueTask<TResult>(handlerResult));
        await using var provider = Create(handler.Object);

        return await provider.GetRequiredService<IMediator>().Send(query, cancellationToken);
    }

    private static ServiceProvider Create<THandler>(THandler handler)
        where THandler : class
    {
        var users = new Mock<IUserQueryRepository>(MockBehavior.Strict);
        users.Setup(repository => repository.LoadUserStatusDetailsAsync(It.IsAny<UserId>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserStatusDetailsReadModel(UserStatus.Active));
        var feeds = new Mock<IFeedQueryRepository>(MockBehavior.Strict);
        feeds.Setup(repository => repository.ExistsAsync(It.IsAny<UserId>(), It.IsAny<Slug>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var tags = new Mock<ITagQueryRepository>(MockBehavior.Strict);
        tags.Setup(repository => repository.ExistsAsync(It.IsAny<UserId>(), It.IsAny<Slug>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var subscriptions = new Mock<ISubscriptionQueryRepository>(MockBehavior.Strict);
        subscriptions.Setup(repository => repository.ExistsAsync(It.IsAny<Slug>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["PersistentSessionOptions:IdleTimeoutInDays"] = "30",
            ["PersistentSessionOptions:AbsoluteLifetimeInDays"] = "90",
            ["EmailConfirmationOptions:IsEnabled"] = "true",
            ["EmailConfirmationOptions:LifetimeInHours"] = "24",
            ["EmailConfirmationOptions:From"] = "no-reply@example.test",
            ["EmailConfirmationOptions:Uri"] = "https://example.test/confirm-email",
        }).Build();

        return new ServiceCollection()
            .AddApplication(configuration)
            .AddSingleton(users.Object)
            .AddSingleton(feeds.Object)
            .AddSingleton(tags.Object)
            .AddSingleton(subscriptions.Object)
            .AddSingleton(handler)
            .BuildServiceProvider();
    }
}
