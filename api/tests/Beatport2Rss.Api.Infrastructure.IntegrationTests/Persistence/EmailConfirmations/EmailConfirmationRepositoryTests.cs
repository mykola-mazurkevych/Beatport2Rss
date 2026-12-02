using System.Data.Common;

using Beatport2Rss.Api.Application;
using Beatport2Rss.Api.Application.Interfaces.Persistence;
using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.UseCases.EmailConfirmations.Commands;
using Beatport2Rss.Api.Application.UseCases.Users.IntegrationEvents;
using Beatport2Rss.Api.Domain.EmailConfirmations;
using Beatport2Rss.Api.Domain.Users;
using Beatport2Rss.Api.Domain.UserPlans;
using Beatport2Rss.Api.Infrastructure.Persistence;
using Beatport2Rss.Api.Infrastructure.Persistence.Repositories;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.Email.Interfaces;
using Beatport2Rss.Common.Email.Models;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;
using Beatport2Rss.Common.IntegrationEvents;
using Beatport2Rss.Common.IntegrationEvents.EmailConfirmations;
using Beatport2Rss.Common.IntegrationEvents.Users;
using Beatport2Rss.Common.Miscellaneous.Interfaces;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using JasperFx;
using JasperFx.CodeGeneration.Model;

using Mediator;

using Moq;

using Npgsql;

using Wolverine;
using Wolverine.EntityFrameworkCore;
using Wolverine.Postgresql;

using Xunit;

using CurrentConfirmationOptions = Beatport2Rss.Api.Application.Options.EmailConfirmationOptions;

namespace Beatport2Rss.Api.Infrastructure.IntegrationTests.Persistence.EmailConfirmations;

public sealed class EmailConfirmationRepositoryTests
{
    private const string ConnectionVariable = "EMAIL_CONFIRMATION_TEST_POSTGRES";
    private static readonly DateTimeOffset IssuedAt = new(2026, 11, 19, 12, 0, 0, TimeSpan.Zero);

    public static bool HasPostgres => !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ConnectionVariable));

    [Fact(Skip = "Set EMAIL_CONFIRMATION_TEST_POSTGRES to run against PostgreSQL.", SkipUnless = nameof(HasPostgres))]
    public async Task Confirmation_ConcurrentRequestsAndEmailChanges_AreSerialized()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable(ConnectionVariable))
        {
            Database = $"email_confirmation_test_{Guid.NewGuid():N}",
            Pooling = false,
        };
        var dbOptions = new DbContextOptionsBuilder<ApiDbContext>().UseNpgsql(connection.ConnectionString).Options;
        await using var db = new ApiDbContext(dbOptions);
        await db.Database.EnsureCreatedAsync(cancellationToken);

        try
        {
            await SeedDemoUserPlanAsync(db, cancellationToken);
            await CreateEmailConfirmationsViewAsync(db, cancellationToken);
            var user = User.Create(UserId.Create(Guid.NewGuid()), IssuedAt, EmailAddress.Create("user@example.test"),
                PasswordHash.Create("test-hash"), null, null, UserStatus.Pending, null, UserPlanIds.Demo);

            var received = new TaskCompletionSource<EmailConfirmationId>(TaskCreationOptions.RunContinuationsAsynchronously);
            var gate = new ConfirmationPublishGate();
            var lockAttempts = new UserLockInterceptor();
            EmailData? sentEmailData = null;
            var sender = new CapturingEmailSender((emailData, key, _) =>
            {
                sentEmailData = emailData;
                received.TrySetResult(EmailConfirmationId.Create(Guid.Parse(key!)));
            });
            using var host = Host.CreateDefaultBuilder()
                .ConfigureLogging(logging => logging.SetMinimumLevel(LogLevel.Warning))
                .ConfigureServices(services =>
                {
                    services.AddApplication(CreateConfiguration());
                    services.AddDbContext<ApiDbContext>(options =>
                        options.UseNpgsql(connection.ConnectionString).AddInterceptors(lockAttempts));
                    services.AddTransient<ITransactionFactory, TransactionFactory>();
                    services.AddTransient(provider => provider.GetRequiredService<ApiDbContext>().EmailConfirmationQueryModels.AsNoTracking());
                    services.AddTransient(provider => provider.GetRequiredService<ApiDbContext>().Users);
                    services.AddTransient<IUserCommandRepository, UserCommandRepository>();
                    services.AddTransient<IEmailConfirmationCommandRepository, EmailConfirmationCommandRepository>();
                    services.AddSingleton<IClock>(new FixedClock(IssuedAt));
                    services.AddTransient<IEmailConfirmationQueryRepository, EmailConfirmationQueryRepository>();
                    services.AddSingleton<IEmailSender>(sender);
                    services.AddScoped<IIntegrationEventOutbox>(provider =>
                        new TestIntegrationEventOutbox(provider.GetRequiredService<IDbContextOutbox<ApiDbContext>>(), gate));
                    services.AddScoped<IUnitOfWork>(provider =>
                        new TestWolverineUnitOfWork(provider.GetRequiredService<IDbContextOutbox<ApiDbContext>>()));
                    services.AddWolverine(options =>
                    {
                        options.ServiceLocationPolicy = ServiceLocationPolicy.AllowedButWarn;
                        options.PersistMessagesWithPostgresql(connection.ConnectionString, "api_messaging")
                            .OverrideAutoCreateResources(AutoCreate.All);
                        options.UseEntityFrameworkCoreTransactions();
                        options.Policies.AutoApplyTransactions();
                        options.Discovery.IncludeAssembly(typeof(ApiApplication).Assembly);
                        options.Policies.UseDurableLocalQueues();
                        options.LocalQueue("user-created-confirmation").Sequential().UseDurableInbox();
                        options.PublishMessage<UserCreated>().ToLocalQueue("user-created-confirmation").UseDurableInbox();
                        options.LocalQueueFor<CreateEmailConfirmationCommand>().Sequential().UseDurableInbox();
                        options.LocalQueueFor<EmailConfirmationCreated>().Sequential().UseDurableInbox();
                        options.LocalQueueFor<EmailConfirmed>().Sequential().UseDurableInbox();
                        options.LocalQueueFor<SendEmailConfirmationCommand>().Sequential().UseDurableInbox();
                    });
                })
                .Build();
            await host.StartAsync(cancellationToken);

            var message = new UserCreated(Guid.NewGuid(), IssuedAt, user.Id.Value);
            await using (var scope = host.Services.CreateAsyncScope())
            {
                var context = scope.ServiceProvider.GetRequiredService<ApiDbContext>();
                var outbox = scope.ServiceProvider.GetRequiredService<IDbContextOutbox<ApiDbContext>>();
                await context.Users.AddAsync(user, cancellationToken);
                await outbox.PublishAsync(message);
                await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);
            }

            var deliveredId = await received.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
            db.ChangeTracker.Clear();
            var confirmation = await db.EmailConfirmations.SingleAsync(cancellationToken);
            Assert.Equal(confirmation.Id, deliveredId);
            Assert.NotEqual(message.Id, confirmation.Id.Value);
            Assert.Equal(user.EmailAddress.Value, sentEmailData?.Recipient.EmailAddress);

            await using (var firstScope = host.Services.CreateAsyncScope())
            await using (var secondScope = host.Services.CreateAsyncScope())
            {
                var command = new ConfirmEmailCommand(confirmation.Id, true);
                var first = firstScope.ServiceProvider.GetRequiredService<IMediator>().Send(command, cancellationToken).AsTask();
                try
                {
                    await gate.FirstStaged.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
                    var second = secondScope.ServiceProvider.GetRequiredService<IMediator>().Send(command, cancellationToken).AsTask();
                    await lockAttempts.SecondAttempt.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
                    Assert.False(second.IsCompleted);
                    gate.Release.TrySetResult();
                    var results = await Task.WhenAll(first, second);
                    Assert.All(results, result => Assert.True(result.IsSuccess));
                    Assert.Equal(1, gate.EventCount);
                }
                finally
                {
                    gate.Release.TrySetResult();
                }
            }

            var deadline = DateTimeOffset.UtcNow.AddSeconds(30);
            UserStatus status;
            do
            {
                status = (await db.Users.AsNoTracking().SingleAsync(cancellationToken)).Status;
                if (status == UserStatus.Active)
                {
                    break;
                }

                await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken);
            }
            while (DateTimeOffset.UtcNow < deadline);
            Assert.Equal(UserStatus.Active, status);
            db.ChangeTracker.Clear();
            Assert.NotNull((await db.EmailConfirmations.SingleAsync(cancellationToken)).ConfirmedAt);

            var otherUser = User.Create(UserId.Create(Guid.NewGuid()), IssuedAt, EmailAddress.Create("other@example.test"),
                PasswordHash.Create("test-hash"), null, null, UserStatus.Pending, null, UserPlanIds.Demo);
            var otherConfirmation = EmailConfirmation.Create(
                EmailConfirmationId.Create(Guid.NewGuid()), IssuedAt, otherUser.Id, otherUser.EmailAddress, IssuedAt.AddHours(24));
            await db.Users.AddAsync(otherUser, cancellationToken);
            await db.EmailConfirmations.AddAsync(otherConfirmation, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            db.ChangeTracker.Clear();

            await using (var updateDb = new ApiDbContext(dbOptions))
            await using (var updateTransaction = await updateDb.Database.BeginTransactionAsync(cancellationToken))
            await using (var scope = host.Services.CreateAsyncScope())
            {
                var changingUser = await updateDb.Users.SingleAsync(item => item.Id == otherUser.Id, cancellationToken);
                changingUser.UpdateEmailAddress(EmailAddress.Create("changed@example.test"));
                await updateDb.SaveChangesAsync(cancellationToken);

                var command = new ConfirmEmailCommand(otherConfirmation.Id, true);
                var pending = scope.ServiceProvider.GetRequiredService<IMediator>().Send(command, cancellationToken).AsTask();
                await lockAttempts.ThirdAttempt.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
                Assert.False(pending.IsCompleted);
                await updateTransaction.CommitAsync(cancellationToken);
                Assert.False((await pending).IsSuccess);
                Assert.Equal(1, gate.EventCount);
            }
            Assert.Null((await db.EmailConfirmations.SingleAsync(item => item.Id == otherConfirmation.Id, cancellationToken)).ConfirmedAt);

            await using (var scope = host.Services.CreateAsyncScope())
            {
                await HandleUserCreatedAsync(message, scope.ServiceProvider, cancellationToken);
            }
            Assert.Equal(3, await db.EmailConfirmations.CountAsync(cancellationToken));
            await host.StopAsync(cancellationToken);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task UserCreated_ReplayedEventCreatesSeparateConfirmations()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var dbOptions = new DbContextOptionsBuilder<ApiDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new ApiDbContext(dbOptions);
        await SeedDemoUserPlanAsync(db, cancellationToken);
        var user = User.Create(UserId.Create(Guid.NewGuid()), IssuedAt, EmailAddress.Create("user@example.test"),
            PasswordHash.Create("test-hash"), null, null, UserStatus.Pending, null, UserPlanIds.Demo);
        await db.Users.AddAsync(user, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        var identifiers = new List<EmailConfirmationId>();
        var delivery = new Mock<IIntegrationEventOutbox>(MockBehavior.Strict);
        delivery.Setup(value => value.EnqueueAsync(It.IsAny<EmailConfirmationCreated>(), It.IsAny<CancellationToken>()))
            .Callback<EmailConfirmationCreated, CancellationToken>((message, _) => identifiers.Add(EmailConfirmationId.Create(message.EmailConfirmationId)))
            .Returns(Task.CompletedTask);
        var unit = new Mock<IUnitOfWork>(MockBehavior.Strict);
        unit.Setup(value => value.SaveChangesAsync(cancellationToken))
            .Returns((Func<CancellationToken, Task>)db.SaveChangesAsync);
        await using var services = new ServiceCollection()
            .AddApplication(CreateConfiguration())
            .AddLogging()
            .AddSingleton(db)
            .AddTransient(provider => provider.GetRequiredService<ApiDbContext>().Users)
            .AddTransient<IUserCommandRepository, UserCommandRepository>()
            .AddTransient<IEmailConfirmationCommandRepository, EmailConfirmationCommandRepository>()
            .AddSingleton<IClock>(new FixedClock(IssuedAt.AddHours(25)))
            .AddSingleton<IOptions<CurrentConfirmationOptions>>(new OptionsWrapper<CurrentConfirmationOptions>(
                new CurrentConfirmationOptions
                {
                    IsEnabled = true,
                    LifetimeInHours = 24,
                    From = "Beatport2Rss <no-reply@example.test>",
                    Uri = new Uri("https://example.test/confirm-email"),
                }))
            .AddSingleton(delivery.Object)
            .AddSingleton(unit.Object)
            .BuildServiceProvider();
        var message = new UserCreated(Guid.NewGuid(), IssuedAt, user.Id.Value);

        await HandleUserCreatedAsync(message, services, cancellationToken);
        await HandleUserCreatedAsync(message, services, cancellationToken);

        var confirmations = await db.EmailConfirmations.ToListAsync(cancellationToken);
        Assert.Equal(2, confirmations.Count);
        Assert.Equal(2, identifiers.Distinct().Count());
        Assert.All(confirmations, confirmation =>
        {
            Assert.Contains(confirmation.Id, identifiers);
            Assert.NotEqual(message.Id, confirmation.Id.Value);
            Assert.Equal(user.Id, confirmation.UserId);
            Assert.Equal(user.EmailAddress, confirmation.EmailAddress);
            Assert.Equal(IssuedAt.AddHours(25), confirmation.CreatedAt);
            Assert.Equal(IssuedAt.AddHours(49), confirmation.ExpiresAt);
        });
        delivery.Verify(value => value.EnqueueAsync(It.IsAny<EmailConfirmationCreated>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
        unit.Verify(value => value.SaveChangesAsync(cancellationToken), Times.Exactly(2));
    }

    [Theory]
    [InlineData("disabled")]
    [InlineData("missing")]
    public async Task UserCreated_DoesNotStageUnsendableConfirmation(string scenario)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var dbOptions = new DbContextOptionsBuilder<ApiDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new ApiDbContext(dbOptions);
        await SeedDemoUserPlanAsync(db, cancellationToken);
        var user = User.Create(UserId.Create(Guid.NewGuid()), IssuedAt, EmailAddress.Create("user@example.test"),
            PasswordHash.Create("test-hash"), null, null, UserStatus.Pending, null, UserPlanIds.Demo);
        if (scenario != "missing")
        {
            await db.Users.AddAsync(user, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        }

        var delivery = new Mock<IIntegrationEventOutbox>(MockBehavior.Strict);
        var unit = new Mock<IUnitOfWork>(MockBehavior.Strict);
        await using var services = new ServiceCollection()
            .AddApplication(CreateConfiguration())
            .AddLogging()
            .AddSingleton(db)
            .AddTransient(provider => provider.GetRequiredService<ApiDbContext>().Users)
            .AddTransient<IUserCommandRepository, UserCommandRepository>()
            .AddTransient<IEmailConfirmationCommandRepository, EmailConfirmationCommandRepository>()
            .AddSingleton<IClock>(new FixedClock(IssuedAt))
            .AddSingleton<IOptions<CurrentConfirmationOptions>>(new OptionsWrapper<CurrentConfirmationOptions>(
                new CurrentConfirmationOptions
                {
                    IsEnabled = scenario != "disabled",
                    LifetimeInHours = 24,
                    From = "Beatport2Rss <no-reply@example.test>",
                    Uri = new Uri("https://example.test/confirm-email"),
                }))
            .AddSingleton(delivery.Object)
            .AddSingleton(unit.Object)
            .BuildServiceProvider();

        var message = new UserCreated(Guid.NewGuid(), IssuedAt, user.Id.Value);
        if (scenario == "missing")
        {
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => HandleUserCreatedAsync(message, services, cancellationToken));
        }
        else
        {
            await HandleUserCreatedAsync(message, services, cancellationToken);
        }

        Assert.Empty(await db.EmailConfirmations.ToListAsync(cancellationToken));
        delivery.Verify(value => value.EnqueueAsync(It.IsAny<EmailConfirmationCreated>(), It.IsAny<CancellationToken>()), Times.Never);
        unit.Verify(value => value.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact(Skip = "Set EMAIL_CONFIRMATION_TEST_POSTGRES to run against PostgreSQL.", SkipUnless = nameof(HasPostgres))]
    public async Task Activation_RequiresPendingStatusAndExactEmail()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable(ConnectionVariable))
        {
            Database = $"email_confirmation_test_{Guid.NewGuid():N}",
            Pooling = false,
        };
        var options = new DbContextOptionsBuilder<ApiDbContext>().UseNpgsql(connection.ConnectionString).Options;
        await using var db = new ApiDbContext(options);
        await db.Database.EnsureCreatedAsync(cancellationToken);

        try
        {
            await SeedDemoUserPlanAsync(db, cancellationToken);
            await CreateEmailConfirmationsViewAsync(db, cancellationToken);
            var user = User.Create(UserId.Create(Guid.NewGuid()), IssuedAt, EmailAddress.Create("user@example.test"),
                PasswordHash.Create("test-hash"), null, null, UserStatus.Pending, null, UserPlanIds.Demo);
            var id = EmailConfirmationId.Create(Guid.NewGuid());
            var confirmation = EmailConfirmation.Create(
                id, user.CreatedAt, user.Id, user.EmailAddress, IssuedAt.AddHours(24));
            await db.Users.AddAsync(user, cancellationToken);
            await db.EmailConfirmations.AddAsync(confirmation, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            db.ChangeTracker.Clear();

            var userRepository = new UserCommandRepository(db.Users, db);
            var queryRepository = new EmailConfirmationQueryRepository(db.EmailConfirmationQueryModels.AsNoTracking());
            var readModel = await queryRepository.FindAsync(id, cancellationToken);
            Assert.NotNull(readModel);
            Assert.Equal(confirmation.Id, readModel.Id);
            Assert.Equal(confirmation.ExpiresAt, readModel.ExpiresAt);
            Assert.Null(readModel.ConfirmedAt);
            var changedUser = await db.Users.SingleAsync(cancellationToken);
            changedUser.UpdateEmailAddress(EmailAddress.Create("USER@example.test"));
            db.Entry(changedUser).Property(value => value.EmailAddress).IsModified = true;
            await db.SaveChangesAsync(cancellationToken);
            db.ChangeTracker.Clear();
            Assert.NotNull(await queryRepository.FindAsync(id, cancellationToken));
            Assert.False(await userRepository.ActivatePendingAsync(user.Id, confirmation.EmailAddress, cancellationToken));

            changedUser = await db.Users.SingleAsync(cancellationToken);
            changedUser.UpdateEmailAddress(confirmation.EmailAddress);
            db.Entry(changedUser).Property(value => value.EmailAddress).IsModified = true;
            await db.SaveChangesAsync(cancellationToken);
            db.ChangeTracker.Clear();
            Assert.True(await userRepository.ActivatePendingAsync(user.Id, confirmation.EmailAddress, cancellationToken));
            Assert.False(await userRepository.ActivatePendingAsync(user.Id, confirmation.EmailAddress, cancellationToken));

            changedUser = await db.Users.SingleAsync(cancellationToken);
            Assert.Equal(UserStatus.Active, changedUser.Status);
            changedUser.UpdateStatus(isActive: false);
            await db.SaveChangesAsync(cancellationToken);
            db.ChangeTracker.Clear();
            Assert.False(await userRepository.ActivatePendingAsync(user.Id, confirmation.EmailAddress, cancellationToken));
            Assert.Equal(UserStatus.Inactive, (await db.Users.SingleAsync(cancellationToken)).Status);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task EmailConfirmedDispatchesStatusCommand()
    {
        var userId = UserId.Create(Guid.NewGuid());
        var emailAddress = EmailAddress.Create("user@example.test");
        var activated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var users = new Mock<IUserCommandRepository>(MockBehavior.Strict);
        users.Setup(repository => repository.ActivatePendingAsync(userId, emailAddress, It.IsAny<CancellationToken>()))
            .Callback(() => activated.TrySetResult())
            .ReturnsAsync(true);
        using var host = Host.CreateDefaultBuilder()
            .ConfigureServices(services =>
            {
                services.AddApplication(CreateConfiguration());
                services.AddSingleton(users.Object);
                services.AddSingleton(Mock.Of<IUnitOfWork>());
                services.AddWolverine(options =>
                {
                    options.ServiceLocationPolicy = ServiceLocationPolicy.AllowedButWarn;
                    options.Discovery.IncludeAssembly(typeof(ApiApplication).Assembly);
                    options.LocalQueueFor<EmailConfirmed>().Sequential();
                });
            })
            .Build();
        var cancellationToken = TestContext.Current.CancellationToken;
        await host.StartAsync(cancellationToken);

        var bus = host.Services.GetRequiredService<IMessageBus>();
        await bus.PublishAsync(new EmailConfirmed(Guid.NewGuid(), DateTimeOffset.UtcNow, userId.Value, emailAddress.Value));
        await activated.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

        await host.StopAsync(cancellationToken);
    }

    private static async Task CreateEmailConfirmationsViewAsync(ApiDbContext db, CancellationToken cancellationToken)
    {
        await using var stream = typeof(ApiDbContext).Assembly.GetManifestResourceStream(
            "Beatport2Rss.Api.Infrastructure.Persistence.Views.vwEmailConfirmations.v02.sql")
            ?? throw new InvalidOperationException("The email confirmation view script was not found.");
        using var reader = new StreamReader(stream);
        var sql = await reader.ReadToEndAsync(cancellationToken);
        await db.Database.ExecuteSqlRawAsync(sql, cancellationToken);
    }

    private static async Task SeedDemoUserPlanAsync(ApiDbContext db, CancellationToken cancellationToken)
    {
        await db.UserPlans.AddAsync(
            UserPlan.Create(
                UserPlanIds.Demo,
                IssuedAt,
                "Demo",
                maxFeedsPerUser: 1,
                maxSubscriptionsPerFeed: 10,
                isHidden: false),
            cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }

    private sealed class CapturingEmailSender(Action<EmailData, string?, CancellationToken> onSend) : IEmailSender
    {
        public Task SendAsync<TEmailData>(
            TEmailData emailData,
            string? idempotencyKey = null,
            CancellationToken cancellationToken = default)
            where TEmailData : EmailData
        {
            onSend(emailData, idempotencyKey, cancellationToken);
            return Task.CompletedTask;
        }
    }

    private static IConfiguration CreateConfiguration() =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["EmailConfirmationOptions:IsEnabled"] = "true",
            ["EmailConfirmationOptions:LifetimeInHours"] = "24",
            ["EmailConfirmationOptions:From"] = "Beatport2Rss <no-reply@example.test>",
            ["EmailConfirmationOptions:Uri"] = "https://example.test/confirm-email",
        }).Build();

    private sealed class FixedClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow { get; } = utcNow;
        public DateOnly UtcToday => DateOnly.FromDateTime(UtcNow.UtcDateTime);
    }

    private static Task HandleUserCreatedAsync(UserCreated message, IServiceProvider services, CancellationToken cancellationToken) =>
        UserCreatedHandler.Handle(message, services.GetRequiredService<IMediator>(), cancellationToken);

    internal sealed class TestIntegrationEventOutbox(
        IDbContextOutbox<ApiDbContext> outbox,
        ConfirmationPublishGate gate) : IIntegrationEventOutbox
    {
        public async Task EnqueueAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken = default)
            where TEvent : IIntegrationEvent
        {
            await outbox.PublishAsync(integrationEvent);
            if (integrationEvent is EmailConfirmed && Interlocked.Increment(ref gate.EventCount) == 1)
            {
                gate.FirstStaged.TrySetResult();
                await gate.Release.Task.WaitAsync(cancellationToken);
            }
        }
    }

    internal sealed class ConfirmationPublishGate
    {
        public int EventCount;
        public TaskCompletionSource FirstStaged { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed class UserLockInterceptor : DbCommandInterceptor
    {
        private int _attempts;
        public TaskCompletionSource SecondAttempt { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource ThirdAttempt { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("FOR UPDATE", StringComparison.Ordinal))
            {
                var attempt = Interlocked.Increment(ref _attempts);
                if (attempt == 2)
                {
                    SecondAttempt.TrySetResult();
                }
                else if (attempt == 3)
                {
                    ThirdAttempt.TrySetResult();
                }
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    internal sealed class TestWolverineUnitOfWork(IDbContextOutbox<ApiDbContext> outbox) : IUnitOfWork
    {
        public async Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
            await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);
    }
}
