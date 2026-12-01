using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.Interfaces.Services.Email;
using Beatport2Rss.Api.Application.Options;
using Beatport2Rss.Api.Application.ReadModels.EmailConfirmations;
using Beatport2Rss.Api.Application.UseCases.EmailConfirmations.Commands;
using Beatport2Rss.Api.Domain.EmailConfirmations;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Miscellaneous.Interfaces;

using Moq;

using Xunit;

namespace Beatport2Rss.Api.Application.UnitTests.UseCases.EmailConfirmations;

public sealed class SendEmailConfirmationCommandTests
{
    [Fact]
    public async Task HandleAsync_RequestsConfirmationEmailDelivery()
    {
        var now = new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
        var id = EmailConfirmationId.Create(Guid.NewGuid());
        var cancellationToken = TestContext.Current.CancellationToken;
        var repository = new Mock<IEmailConfirmationQueryRepository>(MockBehavior.Strict);
        repository.Setup(value => value.FindAsync(id, cancellationToken))
            .ReturnsAsync(new EmailConfirmationReadModel(
                id,
                " Test ",
                " User ",
                EmailAddress.Create("user@example.test"),
                now.AddHours(24),
                null));
        var clock = new Mock<IClock>(MockBehavior.Strict);
        clock.SetupGet(value => value.UtcNow).Returns(now);
        var sender = new Mock<IConfirmationEmailSender>(MockBehavior.Strict);
        sender.Setup(value => value.SendAsync(
                new ConfirmationEmailData(
                    "Beatport2Rss <no-reply@example.test>",
                    "user@example.test",
                    "Test, User",
                    "",
                    now.AddHours(24),
                    24),
                id.ToString(),
                cancellationToken))
            .Returns(Task.CompletedTask);
        var options = Microsoft.Extensions.Options.Options.Create(new EmailConfirmationOptions
        {
            IsEnabled = true,
            LifetimeInHours = 24,
            From = "Beatport2Rss <no-reply@example.test>",
        });

        await new SendEmailConfirmationCommandHandler(
                repository.Object,
                sender.Object,
                clock.Object,
                options)
            .HandleAsync(new SendEmailConfirmationCommand(id.Value), cancellationToken);

        sender.Verify(value => value.SendAsync(
            It.IsAny<ConfirmationEmailData>(),
            id.ToString(),
            cancellationToken), Times.Once);
        sender.VerifyNoOtherCalls();
        repository.VerifyAll();
        clock.VerifyAll();
    }
}
