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
        DateTimeOffset? absoluteExpiration = null) =>
        new()
        {
            Id = id,
            CreatedAt = createdAt,
            UserId = userId,
            RefreshTokenHash = refreshTokenHash,
            AbsoluteExpiresAt = absoluteExpiration,
            RefreshTokenExpiresAt = absoluteExpiration ?? refreshTokenExpiresAt,
            UserAgent = userAgent,
            IpAddress = ipAddress,
        };

    public void Refresh(RefreshTokenHash refreshTokenHash, DateTimeOffset refreshTokenExpiresAt)
    {
        RefreshTokenHash = refreshTokenHash;
        // Web enforces inactivity independently of refresh token rotation.
        RefreshTokenExpiresAt = AbsoluteExpiresAt ?? refreshTokenExpiresAt;
    }
}
