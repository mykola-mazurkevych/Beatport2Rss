using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

using Beatport2Rss.Collector.Application;
using Beatport2Rss.Collector.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Collector.Application.UseCases.Releases.Commands;
using Beatport2Rss.Collector.Domain.Feeds;
using Beatport2Rss.Collector.Domain.Subscriptions;
using Beatport2Rss.Collector.Domain.Users;
using Beatport2Rss.Collector.Infrastructure.Messaging;
using Beatport2Rss.Collector.Infrastructure.Persistence;
using Beatport2Rss.Collector.Infrastructure.Persistence.Repositories;
using Beatport2Rss.Collector.Jobs;
using Beatport2Rss.Collector.Jobs.Jobs;
using Beatport2Rss.Common.Beatport.Interfaces;
using Beatport2Rss.Common.Beatport.Interfaces.Models;
using Beatport2Rss.Common.Beatport.Models;
using Beatport2Rss.Common.Domain.Beatport;
using Beatport2Rss.Common.Domain.Feeds;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;
using Beatport2Rss.Common.FluentResults.Extensions;
using Beatport2Rss.Common.IntegrationEvents;
using Beatport2Rss.Common.IntegrationEvents.Releases;
using Beatport2Rss.Common.IntegrationEvents.Subscriptions;
using Beatport2Rss.Common.Miscellaneous.Exceptions;
using Beatport2Rss.Common.Miscellaneous.Interfaces;
using Beatport2Rss.Common.Testing;
using Beatport2Rss.Common.Wolverine.Extensions;

using FluentResults;

using JasperFx;
using JasperFx.CodeGeneration;
using JasperFx.CodeGeneration.Model;
using JasperFx.Resources;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using Moq;

using Npgsql;

using Quartz;

using Wolverine;
using Wolverine.Configuration;
using Wolverine.ErrorHandling;
using Wolverine.Postgresql;
using Wolverine.Runtime.Handlers;

using Xunit;

namespace Beatport2Rss.Collector.Infrastructure.UnitTests.UseCases.Releases.Commands;

[Collection("PostgreSQL")]
public sealed class CollectReleasesRetryTests(PostgresFixture postgres)
{
    [Fact]
    public async Task OnlyCollectionCommandOverridesTheExecutionTimeout()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var observedChains = new ObserveHandlerChainsPolicy();
        using var host = Host.CreateDefaultBuilder()
            .ConfigureServices(services => services.AddWolverine(options =>
            {
                options.Discovery.IncludeAssembly(typeof(CollectorApplication).Assembly);
                options.Policies.Add<TimeoutHandlerPolicy>();
                options.Policies.Add(observedChains);
            }))
            .Build();

        await host.StartAsync(cancellationToken);

        var collection = Assert.Single(observedChains.Chains, chain => chain.MessageType == typeof(CollectReleasesCommand));
        var queueing = Assert.Single(observedChains.Chains, chain => chain.MessageType == typeof(QueueReleaseCollectionCommand));
        Assert.Equal(120, collection.ExecutionTimeoutInSeconds);
        Assert.NotEqual(120, queueing.ExecutionTimeoutInSeconds);

        await host.StopAsync(cancellationToken);
    }

    [Fact]
    public async Task ConcurrentSubscriptionCreationIsRetriedOnUniqueConflict()
    {
        await using var database = await IsolatedPostgresDatabase.CreateAsync(postgres.ConnectionString);
        var race = new SubscriptionCreationRace();
        var client = CreateClientWithTracks();
        client.Setup(value => value.SearchAsync<BeatportReleaseDto>(
                It.IsAny<IReadOnlyDictionary<string, string?>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ReleasePage(1));
        client.Setup(value => value.GetAsync<BeatportReleaseDto>(1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok<BeatportReleaseDto?>(CreateRelease(1)));
        client.Setup(value => value.GetAsync<BeatportLabelDto>(10, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok<BeatportLabelDto?>(new BeatportLabelDto(
                10, "label", "Label", new BeatportImageDto(new Uri("https://example.com/image")))));
        using var host = await CreateHostAsync(client.Object, database.ConnectionString, services =>
            services.AddScoped<IUnitOfWork>(provider =>
                new CoordinatedUnitOfWork(provider.GetRequiredService<CollectorDbContext>(), race)));
        var cancellationToken = TestContext.Current.CancellationToken;
        var subscriptionId = SubscriptionId.Create(Guid.NewGuid());
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CollectorDbContext>();
            var subscription = Subscription.Create(
                subscriptionId,
                DateTimeOffset.UtcNow,
                SubscriptionType.Artist,
                BeatportId.Create(42));
            AddFeed(db, subscription.Id);
            db.Subscriptions.Add(subscription);
            await db.SaveChangesAsync(cancellationToken);
        }

        var bus = host.MessageBus();
        await bus.SendAsync(new SubscriptionRequested(Guid.NewGuid(), DateTimeOffset.UtcNow, SubscriptionType.Label, 10));
        await bus.SendAsync(new CollectReleasesCommand(subscriptionId.Value));
        await race.Completed.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);

        await using var verificationScope = host.Services.CreateAsyncScope();
        var verification = verificationScope.ServiceProvider.GetRequiredService<CollectorDbContext>();
        Assert.Equal(1, await verification.Subscriptions.CountAsync(value => value.Type == SubscriptionType.Label, cancellationToken));
        Assert.Equal(1, await verification.Releases.CountAsync(cancellationToken));
        Assert.Equal(3, race.Attempts);
        await host.StopAsync(cancellationToken);
    }

    [Fact]
    public async Task SubscriptionRequestedCreatesSubscriptionThroughWolverine()
    {
        var client = new Mock<IBeatportClient>();
        client.Setup(value => value.GetAsync<BeatportArtistDto>(42, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok<BeatportArtistDto?>(new BeatportArtistDto(
                42, "artist", "Artist", new BeatportImageDto(new Uri("https://example.com/image")), null, null)));

        using var host = await CreateHostAsync(client.Object);
        var cancellationToken = TestContext.Current.CancellationToken;
        await host.MessageBus().SendAsync(new SubscriptionRequested(
            Guid.NewGuid(), DateTimeOffset.UtcNow, SubscriptionType.Artist, 42));
        var committedEvents = host.Services.GetRequiredService<CommittedEvents>();
        await committedEvents.Completed.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

        await using var scope = host.Services.CreateAsyncScope();
        var subscription = await scope.ServiceProvider.GetRequiredService<CollectorDbContext>()
            .Subscriptions.SingleAsync(cancellationToken);
        var subscriptionCreated = Assert.Single(committedEvents.Events.OfType<SubscriptionCreated>());
        Assert.Equal(42, subscription.BeatportId.Value);
        Assert.Equal(subscription.Id.Value, subscriptionCreated.SubscriptionId);
    }

    [Fact]
    public async Task CollectionJobUsesUtcForItsSchedule()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["CollectorJobOptions:CollectReleasesCronSchedule"] = "0 0 3 ? * FRI",
            })
            .Build();
        using var host = Host.CreateDefaultBuilder()
            .ConfigureServices(services => services.AddCollectorJobs(configuration))
            .Build();
        var cancellationToken = TestContext.Current.CancellationToken;
        await host.StartAsync(cancellationToken);
        var scheduler = await host.Services.GetRequiredService<ISchedulerFactory>().GetScheduler(cancellationToken);
        var triggers = await scheduler.GetTriggersOfJob(new JobKey(nameof(CollectReleasesJob)), cancellationToken);

        var trigger = Assert.IsType<ICronTrigger>(Assert.Single(triggers), exactMatch: false);
        Assert.Equal(TimeZoneInfo.Utc, trigger.TimeZone);
        await host.StopAsync(cancellationToken);
    }

    [Fact]
    public async Task QueuedSubscriptionsArePersistedWhileProcessingIsBlocked()
    {
        await using var database = await IsolatedPostgresDatabase.CreateAsync(postgres.ConnectionString);
        var connectionString = database.ConnectionString;
        var firstStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var requests = 0;
        var client = new Mock<IBeatportClient>();
        client.Setup(value => value.SearchAsync<BeatportReleaseDto>(
                It.IsAny<IReadOnlyDictionary<string, string?>>(), It.IsAny<CancellationToken>()))
            .Returns(async (IReadOnlyDictionary<string, string?> _, CancellationToken token) =>
            {
                if (Interlocked.Increment(ref requests) == 1)
                {
                    firstStarted.TrySetResult();
                    await release.Task.WaitAsync(token);
                }
                else
                {
                    secondStarted.TrySetResult();
                }

                return ReleasePage();
            });

        using var host = await CreateHostAsync(client.Object, connectionString);
        var cancellationToken = TestContext.Current.CancellationToken;
        await SeedAsync(host.Services, includeSecondSubscription: true, cancellationToken);

        try
        {
            await ExecuteJobAsync(host.Services, cancellationToken);
            await firstStarted.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);

            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            long count = 0;
            for (var i = 0; i < 50 && count < 2; i++)
            {
                await using var query = new NpgsqlCommand(
                    "SELECT count(*) FROM collector_test_messaging.wolverine_incoming_envelopes WHERE message_type LIKE '%CollectReleasesCommand%'",
                    connection);
                count = (long)(await query.ExecuteScalarAsync(cancellationToken))!;
                if (count < 2)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken);
                }
            }

            Assert.Equal(2, count);
            Assert.Equal(1, requests);
        }
        finally
        {
            release.TrySetResult();
        }

        await secondStarted.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
        await host.StopAsync(cancellationToken);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task RetriesWholeSubscriptionWithoutRetainingPartialAttempt(int failureType)
    {
        var client = CreateClientWithTracks();
        client.Setup(value => value.SearchAsync<BeatportReleaseDto>(
                It.IsAny<IReadOnlyDictionary<string, string?>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ReleasePage(1, 2));
        var secondReleaseRequests = 0;
        client.Setup(value => value.GetAsync<BeatportReleaseDto>(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((int id, CancellationToken _) =>
            {
                if (id == 2 && Interlocked.Increment(ref secondReleaseRequests) == 1)
                {
                    if (failureType == 1)
                    {
                        throw new HttpRequestException("Network error");
                    }

                    if (failureType == 2)
                    {
                        throw new TaskCanceledException("Timeout");
                    }

                    return Result.Fail<BeatportReleaseDto?>(Result.TooManyRequests("Rate limited").Errors);
                }

                return Result.Ok<BeatportReleaseDto?>(CreateRelease(id));
            });

        using var host = await CreateHostAsync(client.Object);
        var cancellationToken = TestContext.Current.CancellationToken;
        await SeedAsync(host.Services, includeSecondSubscription: false, cancellationToken);

        await ExecuteJobAsync(host.Services, cancellationToken);
        await host.Services.GetRequiredService<CommittedEvents>().Completed.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);

        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CollectorDbContext>();
        var subscription = await db.Subscriptions.SingleAsync(
            value =>
            db.Feeds.Any(feed => feed.Subscriptions.Any(link => link.SubscriptionId == value.Id)),
            cancellationToken);
        Assert.Equal(new DateOnly(2026, 11, 12), subscription.RefreshedAt);
        Assert.Equal(2, await db.Releases.CountAsync(cancellationToken));
        Assert.Equal(2, host.Services.GetRequiredService<CommittedEvents>().Events.OfType<ReleaseCollected>().Count());
        Assert.Equal(2, secondReleaseRequests);
        client.Verify(
            value => value.SearchAsync<BeatportReleaseDto>(
            It.IsAny<IReadOnlyDictionary<string, string?>>(), It.IsAny<CancellationToken>()),
            Times.Exactly(2));
    }

    [Fact]
    public async Task ExhaustedRetriesLeaveDateUnchangedAndNextSubscriptionIsProcessed()
    {
        var requests = new ConcurrentQueue<string>();
        var client = new Mock<IBeatportClient>();
        client.Setup(value => value.SearchAsync<BeatportReleaseDto>(
                It.IsAny<IReadOnlyDictionary<string, string?>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyDictionary<string, string?> parameters, CancellationToken _) =>
            {
                var artistId = parameters["artist_id"]!;
                requests.Enqueue(artistId);
                return artistId == "42"
                    ? Result.Fail<(IReadOnlyCollection<IBeatportDto> Items, int TotalItemsCount)>(Result.TooManyRequests("Rate limited").Errors)
                    : ReleasePage();
            });

        using var host = await CreateHostAsync(client.Object);
        var cancellationToken = TestContext.Current.CancellationToken;
        await SeedAsync(host.Services, includeSecondSubscription: true, cancellationToken);

        await ExecuteJobAsync(host.Services, cancellationToken);
        await host.Services.GetRequiredService<CommittedEvents>().Completed.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);

        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CollectorDbContext>();
        var subscriptions = await db.Subscriptions.Where(value =>
            db.Feeds.Any(feed => feed.Subscriptions.Any(link => link.SubscriptionId == value.Id))).ToListAsync(cancellationToken);
        Assert.Equal(new DateOnly(2026, 11, 1), subscriptions.Single(value => value.BeatportId.Value == 42).RefreshedAt);
        Assert.Equal(new DateOnly(2026, 11, 12), subscriptions.Single(value => value.BeatportId.Value == 43).RefreshedAt);
        Assert.Equal(["42", "42", "42", "42", "42", "42", "43"], requests.ToArray());
    }

    private static async Task<IHost> CreateHostAsync(
        IBeatportClient client,
        string? connectionString = null,
        Action<IServiceCollection>? configureServices = null)
    {
        var databaseName = Guid.NewGuid().ToString();
        var host = Host.CreateDefaultBuilder()
            .ConfigureServices(services =>
            {
                services.AddApplication();
                services.AddSingleton(client);
                services.AddSingleton<IClock, TestClock>();
                services.AddSingleton<CommittedEvents>();
                services.AddDbContext<CollectorDbContext>(options =>
                {
                    if (connectionString is null)
                    {
                        options.UseInMemoryDatabase(databaseName);
                    }
                    else
                    {
                        options.UseNpgsql(connectionString);
                    }
                });
                services.AddTransient(provider => provider.GetRequiredService<CollectorDbContext>().Subscriptions);
                services.AddTransient(provider => provider.GetRequiredService<CollectorDbContext>().Genres);
                services.AddTransient(provider => provider.GetRequiredService<CollectorDbContext>().Releases);
                services.AddTransient(provider => provider.GetRequiredService<CollectorDbContext>().Users);
                services.AddTransient(provider => provider.GetRequiredService<CollectorDbContext>().Feeds);
                services.AddTransient<IUserCommandRepository, UserCommandRepository>();
                services.AddTransient<IFeedCommandRepository, FeedCommandRepository>();
                services.AddTransient<ISubscriptionCommandRepository, SubscriptionCommandRepository>();
                services.AddTransient<IGenreCommandRepository, GenreCommandRepository>();
                services.AddTransient<IReleaseCommandRepository, ReleaseCommandRepository>();
                services.AddScoped<TestOutbox>();
                services.AddScoped<IUnitOfWork>(provider => provider.GetRequiredService<TestOutbox>());
                services.AddScoped<IIntegrationEventOutbox>(provider => provider.GetRequiredService<TestOutbox>());
                configureServices?.Invoke(services);
                services.AddWolverine(options =>
                {
                    options.ServiceLocationPolicy = ServiceLocationPolicy.AllowedButWarn;
                    options.Discovery.IncludeAssembly(typeof(CollectorApplication).Assembly);
                    options.Retries<DbUpdateConcurrencyException>();
                    var queue = options.LocalQueueFor<CollectReleasesCommand>().Sequential();
                    if (connectionString is not null)
                    {
                        options.PersistMessagesWithPostgresql(connectionString, "collector_test_messaging");
                        options.Policies.UseDurableLocalQueues();
                        queue.UseDurableInbox();
                    }

                    options.OnException<HttpRequestException>().RetryWithCooldown(
                        TimeSpan.FromMilliseconds(10),
                        TimeSpan.FromMilliseconds(10),
                        TimeSpan.FromMilliseconds(10),
                        TimeSpan.FromMilliseconds(10),
                        TimeSpan.FromMilliseconds(10));
                    options.OnException<RetryableException>().RetryWithCooldown(
                        TimeSpan.FromMilliseconds(10),
                        TimeSpan.FromMilliseconds(10),
                        TimeSpan.FromMilliseconds(10),
                        TimeSpan.FromMilliseconds(10),
                        TimeSpan.FromMilliseconds(10));
                });
                if (connectionString is not null)
                {
                    services.AddResourceSetupOnStartup();
                }
            })
            .Build();
        if (connectionString is not null)
        {
            await using var scope = host.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<CollectorDbContext>().Database.EnsureCreatedAsync();
        }

        await host.StartAsync();
        return host;
    }

    private static async Task SeedAsync(IServiceProvider services, bool includeSecondSubscription, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CollectorDbContext>();
        var subscription = Subscription.Create(
            SubscriptionId.Create(Guid.NewGuid()),
            DateTimeOffset.UtcNow,
            SubscriptionType.Artist,
            BeatportId.Create(42));
        AddFeed(db, subscription.Id);
        subscription.MarkRefreshed(new DateOnly(2026, 11, 1));
        db.Subscriptions.Add(subscription);
        if (includeSecondSubscription)
        {
            var secondSubscription = Subscription.Create(
                SubscriptionId.Create(Guid.NewGuid()),
                DateTimeOffset.UtcNow,
                SubscriptionType.Artist,
                BeatportId.Create(43));
            AddFeed(db, secondSubscription.Id);
            secondSubscription.MarkRefreshed(new DateOnly(2026, 11, 2));
            db.Subscriptions.Add(secondSubscription);
        }

        db.Subscriptions.Add(
            Subscription.Create(
                SubscriptionId.Create(Guid.NewGuid()),
                DateTimeOffset.UtcNow,
                SubscriptionType.Label,
                BeatportId.Create(10)));
        await db.SaveChangesAsync(cancellationToken);
    }

    private static void AddFeed(CollectorDbContext db, SubscriptionId subscriptionId)
    {
        var user = User.Create(UserId.Create(Guid.NewGuid()), DateTimeOffset.UtcNow);
        var feed = Feed.Create(FeedId.Create(Guid.NewGuid()), DateTimeOffset.UtcNow, user.Id);
        feed.AddSubscription(subscriptionId);
        db.Users.Add(user);
        db.Feeds.Add(feed);
    }

    private static async Task ExecuteJobAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var job = ActivatorUtilities.CreateInstance<CollectReleasesJob>(scope.ServiceProvider);
        await job.Execute(Mock.Of<IJobExecutionContext>(), cancellationToken);
    }

    private static BeatportReleaseDto CreateRelease(int id) =>
        new(
            id,
            $"release-{id}",
            [],
            [],
            new BeatportReleaseLabelDto(10, "label", "label"),
            "catalog",
            "release",
            null,
            new DateOnly(2026, 11, 12),
            new DateOnly(2026, 11, 12),
            new BeatportImageDto(new Uri("https://example.com/image")),
            1,
            [new Uri($"https://api.beatport.com/v4/catalog/tracks/{100 + id}/")]);

    private static Mock<IBeatportClient> CreateClientWithTracks()
    {
        var client = new Mock<IBeatportClient>();
        client.Setup(value => value.GetAsync<BeatportTrackDto>(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((int id, CancellationToken _) =>
                Result.Ok<BeatportTrackDto?>(new BeatportTrackDto(
                    id,
                    $"track-{id}",
                    1,
                    "Track",
                    "Original Mix",
                    120_000,
                    new Uri("https://example.com/sample"),
                    new BeatportGenreDto(5, "house", "House"),
                    [],
                    [])));
        return client;
    }

    private static Result<(IReadOnlyCollection<IBeatportDto> Items, int TotalItemsCount)> ReleasePage(params int[] ids) =>
        Result.Ok<(IReadOnlyCollection<IBeatportDto> Items, int TotalItemsCount)>((ids.Select(id => new SearchHit(id, "release", "Release")).ToArray(), ids.Length));

    private sealed record SearchHit(int Id, string Slug, string Name) : IBeatportDto;

    private sealed class TestClock : IClock
    {
        public DateTimeOffset UtcNow => new(2026, 11, 12, 3, 0, 0, TimeSpan.Zero);
        public DateOnly UtcToday => new(2026, 11, 12);
    }

    private sealed class IsolatedPostgresDatabase(string adminConnectionString, Guid databaseId) : IAsyncDisposable
    {
        public string ConnectionString => new NpgsqlConnectionStringBuilder(adminConnectionString)
        {
            Database = $"collector_test_{databaseId:N}",
            Pooling = false,
        }.ConnectionString;

        [SuppressMessage("Security", "CA2100", Justification = "The database identifier is generated from a GUID and cannot be parameterized.")]
        public static async Task<IsolatedPostgresDatabase> CreateAsync(string adminConnectionString)
        {
            var databaseId = Guid.NewGuid();
            await using var connection = new NpgsqlConnection(adminConnectionString);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"CREATE DATABASE \"collector_test_{databaseId:N}\"", connection);
            await command.ExecuteNonQueryAsync();
            return new IsolatedPostgresDatabase(adminConnectionString, databaseId);
        }

        [SuppressMessage("Security", "CA2100", Justification = "The database identifier is generated from a GUID and cannot be parameterized.")]
        public async ValueTask DisposeAsync()
        {
            await using var connection = new NpgsqlConnection(adminConnectionString);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"DROP DATABASE \"collector_test_{databaseId:N}\" WITH (FORCE)", connection);
            await command.ExecuteNonQueryAsync();
        }
    }

    private sealed class CommittedEvents
    {
        public ConcurrentBag<IIntegrationEvent> Events { get; } = [];
        public TaskCompletionSource Completed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed class SubscriptionCreationRace
    {
        private int _attempts;
        private int _saves;

        public int Attempts => Volatile.Read(ref _attempts);
        public TaskCompletionSource BothStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Completed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int RecordAttempt() => Interlocked.Increment(ref _attempts);

        public int RecordSave() => Interlocked.Increment(ref _saves);
    }

    private sealed class CoordinatedUnitOfWork(CollectorDbContext db, SubscriptionCreationRace race) : IUnitOfWork
    {
        public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            var attempt = race.RecordAttempt();
            if (attempt <= 2)
            {
                if (attempt == 2)
                {
                    race.BothStarted.TrySetResult();
                }

                await race.BothStarted.Task.WaitAsync(cancellationToken);
            }

            await db.SaveChangesAsync(cancellationToken);
            if (race.RecordSave() == 2)
            {
                race.Completed.TrySetResult();
            }
        }
    }

    private sealed class TestOutbox(CollectorDbContext db, CommittedEvents committedEvents) :
        IUnitOfWork, IIntegrationEventOutbox
    {
        private readonly List<IIntegrationEvent> _pendingEvents = [];

        public Task EnqueueAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken = default)
            where TEvent : IIntegrationEvent
        {
            _pendingEvents.Add(integrationEvent);
            return Task.CompletedTask;
        }

        public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            await db.SaveChangesAsync(cancellationToken);
            foreach (var integrationEvent in _pendingEvents)
            {
                committedEvents.Events.Add(integrationEvent);
            }

            _pendingEvents.Clear();
            committedEvents.Completed.TrySetResult();
        }
    }

    private sealed class ObserveHandlerChainsPolicy : IHandlerPolicy
    {
        public IReadOnlyList<HandlerChain> Chains { get; private set; } = [];

        public void Apply(IReadOnlyList<HandlerChain> chains, GenerationRules rules, IServiceContainer container) =>
            Chains = chains;
    }
}
