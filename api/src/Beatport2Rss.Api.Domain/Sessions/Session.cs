using Beatport2Rss.Common.Domain.Constants;
using Beatport2Rss.Common.Domain.Interfaces;
using Beatport2Rss.Common.Domain.Users;

namespace Beatport2Rss.Api.Domain.Sessions;

public sealed class Session :
    IAggregateRoot<SessionId>
{
    public const int UserAgentMaxLength = MaxLengthConstants.UserAgent;
    public const int IpAddressMaxLength = MaxLengthConstants.IpAddress;

    private Session()
    {
    }

    public SessionId Id { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public UserId UserId { get; private set; }

    public RefreshTokenHash RefreshTokenHash { get; private set; }
    public DateTimeOffset RefreshTokenExpiresAt { get; private set; }
    public DateTimeOffset? AbsoluteExpiresAt { get; private set; }
    public int? IdleTimeoutInDays { get; private set; }

    public string? UserAgent { get; private set; }
    public string? IpAddress { get; private set; }

    public static Session Create(
        SessionId id,
        DateTimeOffset createdAt,
        UserId userId,
        RefreshTokenHash refreshTokenHash,
        DateTimeOffset refreshTokenExpiresAt,
        string? userAgent,
        string? ipAddress,
        DateTimeOffset? absoluteExpiration = null,
        int? idleTimeoutInDays = null)
    {
        if (absoluteExpiration.HasValue != idleTimeoutInDays.HasValue)
        {
            throw new ArgumentException("Specify the absolute expiration and idle timeout together.");
        }

        return new Session
        {
            Id = id,
            CreatedAt = createdAt,
            UserId = userId,
            RefreshTokenHash = refreshTokenHash,
            AbsoluteExpiresAt = absoluteExpiration,
            IdleTimeoutInDays = idleTimeoutInDays,
            RefreshTokenExpiresAt = absoluteExpiration is { } deadline && idleTimeoutInDays is { } days
                ? createdAt.AddDays(Math.Min(days, (deadline - createdAt).TotalDays))
                : absoluteExpiration ?? refreshTokenExpiresAt,
            UserAgent = userAgent,
            IpAddress = ipAddress,
        };
    }

    public bool TryRecordActivity(DateTimeOffset now)
    {
        if (AbsoluteExpiresAt is not { } deadline || IdleTimeoutInDays is not { } days
            || deadline <= now || RefreshTokenExpiresAt <= now)
        {
            return false;
        }

        var expiration = (deadline - now).TotalDays <= days ? deadline : now.AddDays(days);
        if (expiration > RefreshTokenExpiresAt)
        {
            RefreshTokenExpiresAt = expiration;
        }

        return true;
    }

    public void Refresh(RefreshTokenHash refreshTokenHash, DateTimeOffset refreshTokenExpiresAt)
    {
        RefreshTokenHash = refreshTokenHash;

        if (AbsoluteExpiresAt is null)
        {
            RefreshTokenExpiresAt = refreshTokenExpiresAt;
        }
    }
}
