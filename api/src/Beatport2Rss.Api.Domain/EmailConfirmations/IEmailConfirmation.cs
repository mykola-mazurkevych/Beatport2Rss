namespace Beatport2Rss.Api.Domain.EmailConfirmations;

public interface IEmailConfirmation
{
    DateTimeOffset ExpiresAt { get; }
    DateTimeOffset? ConfirmedAt { get; }
}
