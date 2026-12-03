using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.UseCases.EmailConfirmations.Commands;
using Beatport2Rss.Api.Domain.EmailConfirmations;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;
using Beatport2Rss.Common.FluentResults.Errors;
using Beatport2Rss.Common.IntegrationEvents;
using Beatport2Rss.Common.IntegrationEvents.EmailConfirmations;
using Beatport2Rss.Common.Miscellaneous.Interfaces;

using Moq;

using Xunit;

namespace Beatport2Rss.Api.Application.UnitTests.UseCases.EmailConfirmations;

public sealed class ConfirmEmailCommandTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private readonly Mock<IEmailConfirmationCommandRepository> _confirmations = new(MockBehavior.Strict);
    private readonly Mock<IUserCommandRepository> _users = new(MockBehavior.Strict);
    private readonly Mock<IIntegrationEventOutbox> _outbox = new(MockBehavior.Strict);
    private readonly Mock<IUnitOfWork> _unitOfWork = new(MockBehavior.Strict);
    private readonly Mock<IClock> _clock = new(MockBehavior.Strict);
    private readonly EmailConfirmationId _id = EmailConfirmationId.Create(Guid.NewGuid());
    private readonly UserId _userId = UserId.Create(Guid.NewGuid());
    private readonly EmailAddress _email = EmailAddress.Create("user@example.test");

    [Fact]
    public async Task ValidConfirmation_SavesAndPublishes()
    {
        var confirmation = Arrange();
        EmailConfirmed? published = null;
        ArrangeSave();
        _outbox.Setup(value => value.EnqueueAsync(It.IsAny<EmailConfirmed>(), _token))
            .Callback<EmailConfirmed, CancellationToken>((message, _) => published = message)
            .Returns(Task.CompletedTask);

        var result = await Handler().Handle(new ConfirmEmailConfirmationCommand(_id, true), _token);

        Assert.True(result.IsSuccess);
        Assert.Equal(Now, confirmation.ConfirmedAt);
        Assert.NotNull(published);
        Assert.Equal(_userId.Value, published.UserId);
        Assert.Equal(_email.Value, published.EmailAddress);
        Assert.Equal(Now, published.OccurredAt);
        _unitOfWork.Verify(value => value.SaveChangesAsync(_token), Times.Once);
    }

    [Fact]
    public async Task False_IsRejectedWithoutReadingOrWriting()
    {
        var result = await Handler().Handle(new ConfirmEmailConfirmationCommand(_id, false), _token);
        Assert.IsType<UnprocessableError>(Assert.Single(result.Errors));
        _confirmations.VerifyNoOtherCalls();
        _outbox.VerifyNoOtherCalls();
        _unitOfWork.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public async Task ExpiryBoundary_IsStrict(int offsetSeconds, bool success)
    {
        var confirmation = Arrange(Now.AddSeconds(offsetSeconds));
        if (success)
        {
            ArrangeSave();
        }

        var result = await Handler().Handle(new ConfirmEmailConfirmationCommand(_id, true), _token);
        Assert.Equal(success, result.IsSuccess);
        Assert.Equal(success ? (DateTimeOffset?)Now : null, confirmation.ConfirmedAt);
        if (!success)
        {
            _outbox.VerifyNoOtherCalls();
            _unitOfWork.VerifyNoOtherCalls();
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UnknownOrMismatchedOwner_IsRejectedWithoutWriting(bool unknown)
    {
        var confirmation = Arrange();
        if (unknown)
        {
            _confirmations.Setup(value => value.FindAsync(_id, _token)).ReturnsAsync((EmailConfirmation?)null);
        }
        else
        {
            _users.Setup(value => value.ExistsAsync(_userId, _email, _token)).ReturnsAsync(false);
        }

        var result = await Handler().Handle(new ConfirmEmailConfirmationCommand(_id, true), _token);
        Assert.True(result.IsFailed);
        Assert.Null(confirmation.ConfirmedAt);
        _outbox.VerifyNoOtherCalls();
        _unitOfWork.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public async Task AlreadyConfirmed_ReturnsConflictWithoutAnotherEvent(int expiryOffsetSeconds)
    {
        var confirmation = Arrange(Now.AddSeconds(expiryOffsetSeconds));
        confirmation.Confirm(Now.AddDays(-1));

        var result = await Handler().Handle(new ConfirmEmailConfirmationCommand(_id, true), _token);
        Assert.IsType<ConflictError>(Assert.Single(result.Errors));
        Assert.Equal(Now.AddDays(-1), confirmation.ConfirmedAt);
        _outbox.VerifyNoOtherCalls();
        _unitOfWork.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EnqueueOrSaveFailure_Propagates(bool enqueueFails)
    {
        Arrange();
        _confirmations.Setup(value => value.Update(It.IsAny<EmailConfirmation>()));
        if (enqueueFails)
        {
            _outbox.Setup(value => value.EnqueueAsync(It.IsAny<EmailConfirmed>(), _token))
                .ThrowsAsync(new InvalidOperationException("enqueue failed"));
        }
        else
        {
            _outbox.Setup(value => value.EnqueueAsync(It.IsAny<EmailConfirmed>(), _token)).Returns(Task.CompletedTask);
            _unitOfWork.Setup(value => value.SaveChangesAsync(_token))
                .ThrowsAsync(new InvalidOperationException("save failed"));
        }

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Handler().Handle(new ConfirmEmailConfirmationCommand(_id, true), _token).AsTask());
        if (enqueueFails)
        {
            _unitOfWork.VerifyNoOtherCalls();
        }
    }

    private EmailConfirmation Arrange(DateTimeOffset? expiresAt = null)
    {
        var confirmation = EmailConfirmation.Create(_id, Now.AddDays(-1), _userId, _email, expiresAt ?? Now.AddDays(1));
        _confirmations.Setup(value => value.FindAsync(_id, _token)).ReturnsAsync(confirmation);
        _users.Setup(value => value.ExistsAsync(_userId, _email, _token)).ReturnsAsync(true);
        _clock.SetupGet(value => value.UtcNow).Returns(Now);
        return confirmation;
    }

    private void ArrangeSave()
    {
        _confirmations.Setup(value => value.Update(It.IsAny<EmailConfirmation>()));
        _outbox.Setup(value => value.EnqueueAsync(It.IsAny<EmailConfirmed>(), _token)).Returns(Task.CompletedTask);
        _unitOfWork.Setup(value => value.SaveChangesAsync(_token)).Returns(Task.CompletedTask);
    }

    private ConfirmEmailConfirmationCommandHandler Handler() =>
        new(_confirmations.Object, _users.Object, _outbox.Object, _unitOfWork.Object, _clock.Object);
}
