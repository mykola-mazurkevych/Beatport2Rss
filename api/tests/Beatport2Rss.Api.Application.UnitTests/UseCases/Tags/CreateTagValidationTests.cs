using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.Interfaces.Services.Misc;
using Beatport2Rss.Api.Application.ReadModels.Users;
using Beatport2Rss.Api.Application.UseCases.Feeds.Commands;
using Beatport2Rss.Api.Application.UseCases.Subscriptions.Commands;
using Beatport2Rss.Api.Application.UseCases.Tags.Commands;
using Beatport2Rss.Api.Application.UseCases.Users.Commands;
using Beatport2Rss.Api.Domain.Users;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Tags;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;
using Beatport2Rss.Common.FluentResults.Errors;
using Beatport2Rss.Common.IntegrationEvents;
using Beatport2Rss.Common.IntegrationEvents.Tags;
using Beatport2Rss.Common.Miscellaneous.Interfaces;

using FluentResults;

using FluentValidation;

using Mediator;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Moq;

using Xunit;

namespace Beatport2Rss.Api.Application.UnitTests.UseCases.Tags;

public sealed class CreateTagValidationTests
{
    private static readonly UserId UserId = UserId.Create(Guid.NewGuid());

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public async Task CreateTag_WhenNameIsEmpty_ReturnsValidationResultWithoutWriting(string? name)
    {
        var tagRepository = new Mock<ITagCommandRepository>(MockBehavior.Strict);
        var outbox = new Mock<IIntegrationEventOutbox>(MockBehavior.Strict);
        var unitOfWork = new Mock<IUnitOfWork>(MockBehavior.Strict);
        var slugGenerator = new Mock<ISlugGenerator>(MockBehavior.Strict);
        var clock = new Mock<IClock>(MockBehavior.Strict);
        await using var provider = CreateServices(UserStatus.Active, tagRepository, outbox, unitOfWork, slugGenerator, clock);

        var result = await provider.GetRequiredService<IMediator>()
            .Send(new CreateTagCommand(UserId, name), TestContext.Current.CancellationToken);

        AssertValidationFailure(result);
        tagRepository.VerifyNoOtherCalls();
        outbox.VerifyNoOtherCalls();
        unitOfWork.VerifyNoOtherCalls();
        slugGenerator.VerifyNoOtherCalls();
        clock.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task CreateTag_WhenNameIsTooLong_ReturnsValidationResultWithoutWriting()
    {
        var tagRepository = new Mock<ITagCommandRepository>(MockBehavior.Strict);
        var outbox = new Mock<IIntegrationEventOutbox>(MockBehavior.Strict);
        var unitOfWork = new Mock<IUnitOfWork>(MockBehavior.Strict);
        var slugGenerator = new Mock<ISlugGenerator>(MockBehavior.Strict);
        var clock = new Mock<IClock>(MockBehavior.Strict);
        await using var provider = CreateServices(UserStatus.Active, tagRepository, outbox, unitOfWork, slugGenerator, clock);

        var result = await provider.GetRequiredService<IMediator>()
            .Send(new CreateTagCommand(UserId, new string('x', TagName.MaxLength + 1)), TestContext.Current.CancellationToken);

        AssertValidationFailure(result);
        tagRepository.VerifyNoOtherCalls();
        outbox.VerifyNoOtherCalls();
        unitOfWork.VerifyNoOtherCalls();
        slugGenerator.VerifyNoOtherCalls();
        clock.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task CreateTag_WhenNameIsValid_ContinuesThroughHandler()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var createdAt = DateTimeOffset.UtcNow;
        var tagRepository = new Mock<ITagCommandRepository>(MockBehavior.Strict);
        tagRepository.Setup(repository => repository.ExistsAsync(UserId, TagName.Create("Techno"), cancellationToken))
            .ReturnsAsync(false);
        tagRepository.Setup(repository => repository.AddAsync(It.IsAny<Beatport2Rss.Api.Domain.Tags.Tag>(), cancellationToken))
            .Returns(Task.CompletedTask);
        var outbox = new Mock<IIntegrationEventOutbox>(MockBehavior.Strict);
        outbox.Setup(value => value.EnqueueAsync(It.IsAny<TagCreated>(), cancellationToken))
            .Returns(Task.CompletedTask);
        var unitOfWork = new Mock<IUnitOfWork>(MockBehavior.Strict);
        unitOfWork.Setup(value => value.SaveChangesAsync(cancellationToken))
            .Returns(Task.CompletedTask);
        var slugGenerator = new Mock<ISlugGenerator>(MockBehavior.Strict);
        slugGenerator.Setup(value => value.Generate("Techno")).Returns(Slug.Create("techno"));
        var clock = new Mock<IClock>(MockBehavior.Strict);
        clock.SetupGet(value => value.UtcNow).Returns(createdAt);
        await using var provider = CreateServices(UserStatus.Active, tagRepository, outbox, unitOfWork, slugGenerator, clock);

        var result = await provider.GetRequiredService<IMediator>()
            .Send(new CreateTagCommand(UserId, "Techno"), cancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Equal(TagName.Create("Techno"), result.Value.Name);
        tagRepository.VerifyAll();
        outbox.VerifyAll();
        unitOfWork.VerifyAll();
        slugGenerator.VerifyAll();
    }

    [Fact]
    public async Task CreateTag_WhenUserIsInactive_ReturnsForbiddenBeforeValidation()
    {
        await using var provider = CreateServices(UserStatus.Inactive);

        var result = await provider.GetRequiredService<IMediator>()
            .Send(new CreateTagCommand(UserId, null), TestContext.Current.CancellationToken);

        Assert.IsType<ForbiddenError>(Assert.Single(result.Errors));
    }

    [Fact]
    public async Task UpdateTagName_WhenTagDoesNotExist_ReturnsNotFoundBeforeValidation()
    {
        var tagQueryRepository = new Mock<ITagQueryRepository>(MockBehavior.Strict);
        tagQueryRepository.Setup(repository => repository.ExistsAsync(UserId, Slug.Create("missing"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        await using var provider = CreateServices(UserStatus.Active, tagQueryRepository: tagQueryRepository);

        var result = await provider.GetRequiredService<IMediator>()
            .Send(new UpdateTagNameCommand(UserId, Slug.Create("missing"), null), TestContext.Current.CancellationToken);

        Assert.IsType<NotFoundError>(Assert.Single(result.Errors));
        tagQueryRepository.VerifyAll();
    }

    [Fact]
    public async Task UpdateUserStatus_WhenEmailIsInvalid_ReturnsNonGenericValidationResult()
    {
        await using var provider = CreateServices(UserStatus.Active);

        var result = await provider.GetRequiredService<IMediator>()
            .Send(new UpdateUserStatusCommand(UserId, true, "not-an-email"), TestContext.Current.CancellationToken);

        AssertValidationFailure(result);
    }

    [Fact]
    public void AddApplication_RegistersValidatorsForCommandsWithExistingValidators()
    {
        using var provider = CreateServices(UserStatus.Active);

        Assert.Single(provider.GetServices<IValidator<CreateTagCommand>>());
        Assert.Single(provider.GetServices<IValidator<UpdateTagNameCommand>>());
        Assert.Single(provider.GetServices<IValidator<UpdateFeedCommand>>());
        Assert.Single(provider.GetServices<IValidator<UpdateUserCommand>>());
        Assert.Single(provider.GetServices<IValidator<UpdateUserEmailAddressCommand>>());
        Assert.Single(provider.GetServices<IValidator<UpdateUserPasswordCommand>>());
        Assert.Single(provider.GetServices<IValidator<RequestSubscriptionCommand>>());
    }

    private static ServiceProvider CreateServices(
        UserStatus status,
        Mock<ITagCommandRepository>? tagCommandRepository = null,
        Mock<IIntegrationEventOutbox>? outbox = null,
        Mock<IUnitOfWork>? unitOfWork = null,
        Mock<ISlugGenerator>? slugGenerator = null,
        Mock<IClock>? clock = null,
        Mock<ITagQueryRepository>? tagQueryRepository = null)
    {
        var userQueryRepository = new Mock<IUserQueryRepository>(MockBehavior.Strict);
        userQueryRepository.Setup(repository => repository.LoadUserStatusDetailsAsync(
                It.IsAny<UserId>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserStatusDetailsReadModel(status));

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["PersistentSessionOptions:IdleTimeoutInDays"] = "30",
                ["PersistentSessionOptions:AbsoluteLifetimeInDays"] = "90",
                ["EmailConfirmationOptions:IsEnabled"] = "true",
                ["EmailConfirmationOptions:LifetimeInHours"] = "24",
                ["EmailConfirmationOptions:From"] = "no-reply@example.test",
                ["EmailConfirmationOptions:Uri"] = "https://example.test/confirm-email",
            })
            .Build();

        return new ServiceCollection()
            .AddApplication(configuration)
            .AddSingleton(userQueryRepository.Object)
            .AddSingleton(tagCommandRepository?.Object ?? new Mock<ITagCommandRepository>(MockBehavior.Strict).Object)
            .AddSingleton(tagQueryRepository?.Object ?? new Mock<ITagQueryRepository>(MockBehavior.Strict).Object)
            .AddSingleton(outbox?.Object ?? new Mock<IIntegrationEventOutbox>(MockBehavior.Strict).Object)
            .AddSingleton(unitOfWork?.Object ?? new Mock<IUnitOfWork>(MockBehavior.Strict).Object)
            .AddSingleton(slugGenerator?.Object ?? new Mock<ISlugGenerator>(MockBehavior.Strict).Object)
            .AddSingleton(clock?.Object ?? new Mock<IClock>(MockBehavior.Strict).Object)
            .AddSingleton(new Mock<IUserCommandRepository>(MockBehavior.Strict).Object)
            .AddSingleton(Mock.Of<ISessionCommandRepository>())
            .AddSingleton(Mock.Of<IDatabaseTransaction>())
            .BuildServiceProvider();
    }

    private static void AssertValidationFailure<TValue>(Result<TValue> result)
    {
        var error = Assert.IsType<ValidationError>(Assert.Single(result.Errors));
        Assert.True(error.Metadata.ContainsKey("Name"));
    }

    private static void AssertValidationFailure(Result result)
    {
        var error = Assert.IsType<ValidationError>(Assert.Single(result.Errors));
        Assert.True(error.Metadata.ContainsKey("EmailAddress"));
    }
}
