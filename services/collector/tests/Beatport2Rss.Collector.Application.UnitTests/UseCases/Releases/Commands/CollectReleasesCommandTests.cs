using System.Globalization;
using System.Net;

using Beatport2Rss.Collector.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Collector.Application.Interfaces.Services;
using Beatport2Rss.Collector.Application.UseCases.Releases.Commands;
using Beatport2Rss.Collector.Domain.Genres;
using Beatport2Rss.Collector.Domain.Releases;
using Beatport2Rss.Collector.Domain.Subscriptions;
using Beatport2Rss.Common.Beatport.Interfaces;
using Beatport2Rss.Common.Beatport.Models;
using Beatport2Rss.Common.Domain.Beatport;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;
using Beatport2Rss.Common.FluentResults.Extensions;
using Beatport2Rss.Common.IntegrationEvents;
using Beatport2Rss.Common.IntegrationEvents.Genres;
using Beatport2Rss.Common.IntegrationEvents.Releases;
using Beatport2Rss.Common.Miscellaneous.Exceptions;
using Beatport2Rss.Common.Miscellaneous.Interfaces;
using Beatport2Rss.Common.Pagination.Models;

using FluentResults;

using Microsoft.Extensions.Logging.Abstractions;

using Moq;

using Xunit;

namespace Beatport2Rss.Collector.Application.UnitTests.UseCases.Releases.Commands;

public sealed class CollectReleasesCommandTests
{
    [Fact]
    public async Task HandleAsync_CreatesGenreBeforePublishingReleaseWithGenreId()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var subscription = CreateSubscription();
        var subscriptions = new Mock<ISubscriptionCommandRepository>();
        subscriptions.Setup(value => value.FindAsync(subscription.Id, cancellationToken)).ReturnsAsync(subscription);
        subscriptions.Setup(value => value.HasFeedsAsync(subscription.Id, cancellationToken)).ReturnsAsync(true);
        var releaseRepository = new Mock<IReleaseCommandRepository>();
        releaseRepository.Setup(value => value.FindAllAsync(It.IsAny<IEnumerable<BeatportId>>(), cancellationToken))
            .ReturnsAsync([]);
        releaseRepository.Setup(value => value.AddAsync(It.IsAny<Release>(), cancellationToken))
            .ReturnsAsync((Release release, CancellationToken _) => release);
        Genre? addedGenre = null;
        var genreRepository = new Mock<IGenreCommandRepository>();
        genreRepository.Setup(value => value.ExistsAsync(BeatportId.Create(5), cancellationToken))
            .ReturnsAsync(false);
        genreRepository.Setup(value => value.AddAsync(It.IsAny<Genre>(), cancellationToken))
            .Callback<Genre, CancellationToken>((genre, _) => addedGenre = genre)
            .ReturnsAsync((Genre genre, CancellationToken _) => genre);
        var release = new BeatportReleaseDto(
            1,
            "release",
            [],
            [],
            new BeatportReleaseLabelDto(10, "label"),
            "catalog",
            "Release",
            null,
            new DateOnly(2026, 11, 12),
            new DateOnly(2026, 11, 12),
            new BeatportImageDto(new Uri("https://example.com/image")),
            1,
            [new Uri("https://api.beatport.com/v4/catalog/tracks/101/")]);
        var track = new BeatportTrackDto(
            101,
            "track",
            1,
            "Track",
            "Original Mix",
            120_000,
            new Uri("https://example.com/sample"),
            new BeatportGenreDto(5, "house", "House"),
            [],
            []);
        var client = new Mock<IBeatportClient>();
        client.Setup(value => value.SearchAsync<BeatportReleaseDto>(
                It.Is<IReadOnlyDictionary<string, string?>>(parameters => parameters["page"] == "1"), cancellationToken))
            .ReturnsAsync(Result.Ok(new Page<BeatportNamedDto>(
                [new BeatportNamedDto(1, "release", "Release")],
                new PageInfo(100, 1, 2, "next", null))));
        client.Setup(value => value.SearchAsync<BeatportReleaseDto>(
                It.Is<IReadOnlyDictionary<string, string?>>(parameters => parameters["page"] == "2"), cancellationToken))
            .ReturnsAsync(ReleasePage(1));
        client.Setup(value => value.GetAsync<BeatportReleaseDto>(1, cancellationToken))
            .ReturnsAsync(Result.Ok<BeatportReleaseDto?>(release));
        client.Setup(value => value.GetAsync<BeatportTrackDto>(101, cancellationToken))
            .ReturnsAsync(Result.Ok<BeatportTrackDto?>(track));
        var subscriptionService = new Mock<ISubscriptionService>();
        subscriptionService.Setup(value => value.EnsureSubscriptionExistsAsync(
                It.IsAny<SubscriptionType>(), It.IsAny<BeatportId>(), cancellationToken))
            .ReturnsAsync(Result.Ok());
        var events = new List<IIntegrationEvent>();
        var outbox = new Mock<IIntegrationEventOutbox>();
        outbox.Setup(value => value.EnqueueAsync(It.IsAny<GenreCreated>(), cancellationToken))
            .Callback<GenreCreated, CancellationToken>((message, _) => events.Add(message))
            .Returns(Task.CompletedTask);
        outbox.Setup(value => value.EnqueueAsync(It.IsAny<ReleaseCollected>(), cancellationToken))
            .Callback<ReleaseCollected, CancellationToken>((message, _) => events.Add(message))
            .Returns(Task.CompletedTask);
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(value => value.SaveChangesAsync(cancellationToken)).Returns(Task.CompletedTask);
        var handler = new CollectReleasesCommandHandler(
            Mock.Of<IClock>(value => value.UtcToday == new DateOnly(2026, 11, 12)),
            client.Object,
            releaseRepository.Object,
            genreRepository.Object,
            subscriptions.Object,
            outbox.Object,
            unitOfWork.Object,
            subscriptionService.Object,
            NullLogger<CollectReleasesCommand>.Instance);

        await handler.HandleAsync(new CollectReleasesCommand(subscription.Id.Value), cancellationToken);

        client.Verify(
            value => value.SearchAsync<BeatportReleaseDto>(
                It.Is<IReadOnlyDictionary<string, string?>>(parameters => parameters["page"] == "2"),
                cancellationToken),
            Times.Once);
        releaseRepository.Verify(
            value => value.FindAllAsync(
                It.Is<IEnumerable<BeatportId>>(ids => ids.SequenceEqual(new[] { BeatportId.Create(1) })),
                cancellationToken),
            Times.Once);
        var genreCreated = Assert.IsType<GenreCreated>(events[0]);
        var releaseCollected = Assert.IsType<ReleaseCollected>(events[1]);
        Assert.Equal(5, genreCreated.BeatportId);
        Assert.Equal("House", genreCreated.Name);
        Assert.NotNull(addedGenre);
        Assert.Equal(genreCreated.GenreId, addedGenre.Id.Value);
        Assert.Equal(genreCreated.BeatportId, Assert.Single(releaseCollected.Tracks).GenreBeatportId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HandleAsync_AbortsOnPermanentReleaseFailure(bool stageReleaseBeforeFailure)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var subscription = CreateSubscription();
        var subscriptions = new Mock<ISubscriptionCommandRepository>();
        subscriptions.Setup(value => value.FindAsync(subscription.Id, cancellationToken)).ReturnsAsync(subscription);
        subscriptions.Setup(value => value.HasFeedsAsync(subscription.Id, cancellationToken)).ReturnsAsync(true);
        var releases = new Mock<IReleaseCommandRepository>();
        releases.Setup(value => value.FindAllAsync(It.IsAny<IEnumerable<BeatportId>>(), cancellationToken)).ReturnsAsync([]);
        var client = new Mock<IBeatportClient>();
        client.Setup(value => value.SearchAsync<BeatportReleaseDto>(
            It.IsAny<IReadOnlyDictionary<string, string?>>(), cancellationToken))
            .ReturnsAsync(ReleasePage(1, 2));
        var release = new BeatportReleaseDto(
            1,
            "release",
            [],
            [],
            new BeatportReleaseLabelDto(10, "label"),
            "catalog",
            "Release",
            null,
            new DateOnly(2026, 11, 12),
            new DateOnly(2026, 11, 12),
            new BeatportImageDto(new Uri("https://example.com/image")),
            1,
            stageReleaseBeforeFailure ? [new Uri("https://api.beatport.com/v4/catalog/tracks/101/")] : []);
        var track = new BeatportTrackDto(
            101,
            "track",
            1,
            "Track",
            "Original Mix",
            120_000,
            new Uri("https://example.com/sample"),
            new BeatportGenreDto(5, "house", "House"),
            [],
            []);
        client.Setup(value => value.GetAsync<BeatportTrackDto>(101, cancellationToken))
            .ReturnsAsync(Result.Ok<BeatportTrackDto?>(track));
        var genres = new Mock<IGenreCommandRepository>();
        genres.Setup(value => value.ExistsAsync(BeatportId.Create(5), cancellationToken)).ReturnsAsync(true);
        client.Setup(value => value.GetAsync<BeatportReleaseDto>(1, cancellationToken))
            .ReturnsAsync(Result.Ok<BeatportReleaseDto?>(release));
        client.Setup(value => value.GetAsync<BeatportReleaseDto>(2, cancellationToken))
            .ReturnsAsync(Result.Fail<BeatportReleaseDto?>(Result.NotFound("Missing release").Errors));
        var subscriptionService = new Mock<ISubscriptionService>();
        subscriptionService.Setup(value => value.EnsureSubscriptionExistsAsync(
            It.IsAny<SubscriptionType>(), It.IsAny<BeatportId>(), cancellationToken)).ReturnsAsync(Result.Ok());
        var outbox = new Mock<IIntegrationEventOutbox>();
        var unitOfWork = new Mock<IUnitOfWork>();
        var handler = new CollectReleasesCommandHandler(
            Mock.Of<IClock>(value => value.UtcToday == new DateOnly(2026, 11, 12)),
            client.Object,
            releases.Object,
            genres.Object,
            subscriptions.Object,
            outbox.Object,
            unitOfWork.Object,
            subscriptionService.Object,
            NullLogger<CollectReleasesCommand>.Instance);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new CollectReleasesCommand(subscription.Id.Value), cancellationToken));

        Assert.Contains("Missing release", exception.Message, StringComparison.Ordinal);
        var expectedStagedCount = stageReleaseBeforeFailure ? 1 : 0;
        releases.Verify(value => value.AddAsync(It.IsAny<Release>(), cancellationToken), Times.Exactly(expectedStagedCount));
        outbox.Verify(value => value.EnqueueAsync(It.IsAny<ReleaseCollected>(), cancellationToken), Times.Exactly(expectedStagedCount));
        unitOfWork.Verify(value => value.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        Assert.Null(subscription.RefreshedAt);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task HandleAsync_RetriesOnlyTransientBeatportErrors(int errorIndex)
    {
        var failures = new[]
        {
            Result.TooManyRequests("Rate limited"),
            Result.Transient("Unavailable", HttpStatusCode.ServiceUnavailable),
            Result.RequestTimeout("Timeout"),
            Result.Transient("Network error"),
            Result.NotFound("Missing"),
        };
        var cancellationToken = TestContext.Current.CancellationToken;
        var subscription = CreateSubscription();
        subscription.MarkRefreshed(new DateOnly(2026, 11, 5));
        var client = new Mock<IBeatportClient>();
        client.Setup(value => value.SearchAsync<BeatportReleaseDto>(
                It.IsAny<IReadOnlyDictionary<string, string?>>(), cancellationToken))
            .ReturnsAsync(Result.Fail<Page<BeatportNamedDto>>(failures[errorIndex].Errors));
        var unitOfWork = new Mock<IUnitOfWork>();
        var handler = CreateHandler(subscription, client.Object, unitOfWork.Object);
        var command = new CollectReleasesCommand(subscription.Id.Value);

        if (errorIndex < 4)
        {
            var exception = await Assert.ThrowsAsync<RetryableException>(() => handler.HandleAsync(command, cancellationToken));
            Assert.Equal(failures[errorIndex].Errors[0].Message, exception.Message);
        }
        else
        {
            var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(command, cancellationToken));
            Assert.Contains(failures[errorIndex].Errors[0].Message, exception.Message, StringComparison.Ordinal);
        }

        Assert.Equal(new DateOnly(2026, 11, 5), subscription.RefreshedAt);
        unitOfWork.Verify(value => value.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HandleAsync_PropagatesNetworkErrorsAndRetriesTimeouts(bool timeout)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var subscription = CreateSubscription();
        var client = new Mock<IBeatportClient>();
        Exception failure = timeout ? new TaskCanceledException("Timeout") : new HttpRequestException("Network error");
        client.Setup(value => value.SearchAsync<BeatportReleaseDto>(
                It.IsAny<IReadOnlyDictionary<string, string?>>(), cancellationToken))
            .ThrowsAsync(failure);
        var unitOfWork = new Mock<IUnitOfWork>();
        var handler = CreateHandler(subscription, client.Object, unitOfWork.Object);
        var command = new CollectReleasesCommand(subscription.Id.Value);

        if (timeout)
        {
            var exception = await Assert.ThrowsAsync<RetryableException>(() => handler.HandleAsync(command, cancellationToken));
            Assert.Same(failure, exception.InnerException);
        }
        else
        {
            await Assert.ThrowsAsync<HttpRequestException>(() => handler.HandleAsync(command, cancellationToken));
        }

        Assert.Null(subscription.RefreshedAt);
        unitOfWork.Verify(value => value.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task HandleAsync_DoesNotRetryCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var cancellationToken = cancellation.Token;
        var subscription = CreateSubscription();
        var client = new Mock<IBeatportClient>();
        client.Setup(value => value.SearchAsync<BeatportReleaseDto>(
                It.IsAny<IReadOnlyDictionary<string, string?>>(), cancellationToken))
            .ThrowsAsync(new OperationCanceledException(cancellationToken));
        var unitOfWork = new Mock<IUnitOfWork>();
        var handler = CreateHandler(subscription, client.Object, unitOfWork.Object);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            handler.HandleAsync(new CollectReleasesCommand(subscription.Id.Value), cancellationToken));

        Assert.Null(subscription.RefreshedAt);
        unitOfWork.Verify(value => value.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("en-US", false, "2026-11-02:2026-11-12")]
    [InlineData("uk-UA", true, "2026-10-30:2026-11-12")]
    public async Task HandleAsync_FormatsPublishDatesIndependentlyOfCulture(
        string cultureName, bool previouslyRefreshed, string expectedPublishDate)
    {
        var originalCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
            var cancellationToken = TestContext.Current.CancellationToken;
            var subscription = CreateSubscription();
            if (previouslyRefreshed)
            {
                subscription.MarkRefreshed(new DateOnly(2026, 10, 30));
            }

            IReadOnlyDictionary<string, string?>? queryParameters = null;
            var client = new Mock<IBeatportClient>();
            client.Setup(value => value.SearchAsync<BeatportReleaseDto>(
                    It.IsAny<IReadOnlyDictionary<string, string?>>(), cancellationToken))
                .Callback<IReadOnlyDictionary<string, string?>, CancellationToken>((parameters, _) => queryParameters = parameters)
                .ReturnsAsync(ReleasePage());
            var unitOfWork = new Mock<IUnitOfWork>();
            var handler = CreateHandler(subscription, client.Object, unitOfWork.Object);

            await handler.HandleAsync(new CollectReleasesCommand(subscription.Id.Value), cancellationToken);

            Assert.NotNull(queryParameters);
            Assert.Equal(expectedPublishDate, queryParameters["publish_date"]);
            Assert.Equal(new DateOnly(2026, 11, 12), subscription.RefreshedAt);
            unitOfWork.Verify(value => value.SaveChangesAsync(cancellationToken), Times.Once);
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }
    }

    [Theory]
    [InlineData(true, "2026-11-05:2026-11-12")]
    [InlineData(false, "2026-11-02:2026-11-12")]
    public async Task HandleAsync_RecordsTheDateUsedForCollectionWhenUtcDayChanges(bool previouslyRefreshed, string expectedPublishDate)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var subscription = CreateSubscription();
        if (previouslyRefreshed)
        {
            subscription.MarkRefreshed(new DateOnly(2026, 11, 5));
        }

        var clock = new Mock<IClock>();
        clock.SetupSequence(value => value.UtcToday)
            .Returns(new DateOnly(2026, 11, 12))
            .Returns(new DateOnly(2026, 11, 13));
        IReadOnlyDictionary<string, string?>? queryParameters = null;
        var client = new Mock<IBeatportClient>();
        client.Setup(value => value.SearchAsync<BeatportReleaseDto>(
                It.IsAny<IReadOnlyDictionary<string, string?>>(), cancellationToken))
            .Callback<IReadOnlyDictionary<string, string?>, CancellationToken>((parameters, _) => queryParameters = parameters)
            .ReturnsAsync(ReleasePage());
        var handler = CreateHandler(subscription, client.Object, Mock.Of<IUnitOfWork>(), clock.Object);

        await handler.HandleAsync(new CollectReleasesCommand(subscription.Id.Value), cancellationToken);

        Assert.NotNull(queryParameters);
        Assert.Equal(expectedPublishDate, queryParameters["publish_date"]);
        Assert.Equal(new DateOnly(2026, 11, 12), subscription.RefreshedAt);
    }

    [Fact]
    public async Task HandleAsync_SkipsUnsubscribedSubscription()
    {
        var subscription = CreateSubscription();
        var client = new Mock<IBeatportClient>(MockBehavior.Strict);
        var unitOfWork = new Mock<IUnitOfWork>(MockBehavior.Strict);
        var handler = CreateHandler(subscription, client.Object, unitOfWork.Object, hasFeeds: false);

        await handler.HandleAsync(new CollectReleasesCommand(subscription.Id.Value), TestContext.Current.CancellationToken);

        Assert.Empty(client.Invocations);
        Assert.Empty(unitOfWork.Invocations);
    }

    private static Subscription CreateSubscription()
    {
        var subscription = Subscription.Create(
            SubscriptionId.Create(Guid.NewGuid()),
            DateTimeOffset.UtcNow,
            SubscriptionType.Artist,
            BeatportId.Create(42));
        return subscription;
    }

    private static CollectReleasesCommandHandler CreateHandler(
        Subscription subscription, IBeatportClient client, IUnitOfWork unitOfWork, IClock? clock = null, bool hasFeeds = true)
    {
        clock ??= Mock.Of<IClock>(value => value.UtcToday == new DateOnly(2026, 11, 12));
        var subscriptions = new Mock<ISubscriptionCommandRepository>();
        subscriptions.Setup(value => value.FindAsync(subscription.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(subscription);
        subscriptions.Setup(value => value.HasFeedsAsync(subscription.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(hasFeeds);
        var releases = new Mock<IReleaseCommandRepository>();
        releases.Setup(value => value.FindAllAsync(It.IsAny<IEnumerable<BeatportId>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        return new CollectReleasesCommandHandler(
            clock,
            client,
            releases.Object,
            Mock.Of<IGenreCommandRepository>(),
            subscriptions.Object,
            Mock.Of<IIntegrationEventOutbox>(),
            unitOfWork,
            new UnusedSubscriptionService(),
            NullLogger<CollectReleasesCommand>.Instance);
    }

    private static Result<Page<BeatportNamedDto>> ReleasePage(params int[] ids) =>
        Result.Ok(new Page<BeatportNamedDto>(
            ids.Select(id => new BeatportNamedDto(id, "release", "Release")),
            new PageInfo(100, ids.Length, ids.Length, null, null)));

    private sealed class UnusedSubscriptionService : ISubscriptionService
    {
        public Task<Result> EnsureSubscriptionExistsAsync(
            SubscriptionType subscriptionType,
            BeatportId beatportId,
            CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("No subscriptions should be created when there are no releases.");
    }
}
