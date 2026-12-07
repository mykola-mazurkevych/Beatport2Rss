using Beatport2Rss.Api.Application.UseCases.Subscriptions.Commands;
using Beatport2Rss.Common.Domain.Beatport;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Importer.Importers;

using FluentResults;

using Mediator;

using Moq;

using Xunit;

namespace Beatport2Rss.Importer.UnitTests;

public sealed class SubscriptionImporterTests
{
    [Fact]
    public async Task SubscriptionsAreRequestedThroughApi()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var mediator = new Mock<IMediator>(MockBehavior.Strict);
        var command = new RequestSubscriptionCommand(SubscriptionType.Artist, BeatportId.Create(42));
        mediator.Setup(value => value.Send(command, cancellationToken)).ReturnsAsync(Result.Ok());
        var importer = new SubscriptionImporter(mediator.Object);

        await importer.CreateAsync([new(42, "Artist")], cancellationToken);

        mediator.Verify(value => value.Send(command, cancellationToken), Times.Once);
        mediator.VerifyNoOtherCalls();
    }
}
