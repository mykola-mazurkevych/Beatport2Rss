namespace Beatport2Rss.Api.Application.Interfaces.Services.Email;

public interface IConfirmationEmailSender
{
    Task SendAsync(
        ConfirmationEmailData data,
        string? idempotencyKey = null,
        CancellationToken cancellationToken = default);
}