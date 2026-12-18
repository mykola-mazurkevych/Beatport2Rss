using Beatport2Rss.Api.Domain.Sessions;

namespace Beatport2Rss.Api.Application.Dtos.Sessions;

public sealed record SessionDto(
    AccessToken AccessToken,
    AccessTokenType TokenType,
    int ExpiresIn,
    RefreshToken RefreshToken,
    PersistentSessionPolicy? PersistentSession = null);

public sealed record PersistentSessionPolicy(int IdleTimeoutInDays, DateTimeOffset AbsoluteExpiresAt);
