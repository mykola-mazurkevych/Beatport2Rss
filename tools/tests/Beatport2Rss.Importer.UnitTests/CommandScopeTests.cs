using Beatport2Rss.Api.Application.UseCases.Subscriptions.Commands;
using Beatport2Rss.Common.Domain.Beatport;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Importer.Importers;

using FluentResults;

using Mediator;

using Microsoft.Extensions.DependencyInjection;

using Moq;

using Xunit;

namespace Beatport2Rss.Importer.UnitTests;

public sealed class CommandScopeTests
{
    [Fact]
    public async Task EachCommandUsesAndDisposesItsOwnScope()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var instances = new List<ScopeState>();
        var services = new ServiceCollection()
            .AddScoped(_ =>
            {
                var state = new ScopeState();
                instances.Add(state);
                return state;
            })
            .AddScoped<IMediator>(provider =>
            {
                var state = provider.GetRequiredService<ScopeState>();
                var mediator = new Mock<IMediator>(MockBehavior.Strict);
                mediator.Setup(value => value.Send(It.IsAny<ICommand<Result>>(), cancellationToken))
                    .Returns((ICommand<Result> _, CancellationToken _) =>
                    {
                        Assert.False(state.Disposed);
                        return ValueTask.FromResult(Result.Ok());
                    });
                return mediator.Object;
            });
        await using var provider = services.BuildServiceProvider();
        var factory = provider.GetRequiredService<IServiceScopeFactory>();
        var importer = new TestImporter(factory);

        var first = await importer.Send(1, cancellationToken);
        var second = await importer.Send(2, cancellationToken);

        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        Assert.Equal(2, instances.Count);
        Assert.All(instances, state => Assert.True(state.Disposed));
        Assert.NotSame(instances[0], instances[1]);
    }

    private sealed class ScopeState : IAsyncDisposable
    {
        public bool Disposed { get; private set; }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class TestImporter(IServiceScopeFactory factory) : ImporterBase(factory)
    {
        public Task<Result> Send(int id, CancellationToken cancellationToken) =>
            SendAsync(new RequestSubscriptionCommand(SubscriptionType.Artist, BeatportId.Create(id)), cancellationToken);
    }
}
