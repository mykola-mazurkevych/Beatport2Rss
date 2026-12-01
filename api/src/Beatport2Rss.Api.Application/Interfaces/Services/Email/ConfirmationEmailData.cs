namespace Beatport2Rss.Api.Application.Interfaces.Services.Email;

public sealed record ConfirmationEmailData(
    string Sender,
    string RecipientAddress,
    string? RecipientName,
    string ConfirmationLink,
    DateTimeOffset ExpiresAt,
    int LifetimeInHours);
