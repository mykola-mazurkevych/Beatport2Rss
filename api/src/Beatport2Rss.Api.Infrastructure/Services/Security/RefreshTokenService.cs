using System.Security.Cryptography;
using System.Text;

using Beatport2Rss.Api.Application.Interfaces.Services.Security;
using Beatport2Rss.Api.Domain.Sessions;
using Beatport2Rss.Api.Infrastructure.Options;
using Beatport2Rss.Common.Miscellaneous.Interfaces;

using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace Beatport2Rss.Api.Infrastructure.Services.Security;

internal sealed class RefreshTokenService(
    IClock clock,
    IOptions<JwtOptions> jwtOptions,
    IOptions<RefreshTokenOptions> options) :
    IRefreshTokenService
{
    private readonly RefreshTokenOptions _options = options.Value;

    public (RefreshToken RefreshToken, DateTimeOffset ExpiresAt) Generate()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        var encoded = WebEncoders.Base64UrlEncode(bytes);
        var refreshToken = RefreshToken.Create(encoded);

        var expiresAt = clock.UtcNow.AddSeconds(_options.ExpiresIn);

        return (refreshToken, expiresAt);
    }

    public (RefreshToken RefreshToken, DateTimeOffset ExpiresAt) Rotate(SessionId sessionId, RefreshToken current, Guid rotationId)
    {
        // Bind the successor to this session, predecessor and attempt. The database keeps only its hash.
        var bytes = HKDF.DeriveKey(
            HashAlgorithmName.SHA256,
            Encoding.UTF8.GetBytes(jwtOptions.Value.SigningKey),
            32,
            salt: Encoding.UTF8.GetBytes(current.Value),
            info: Encoding.UTF8.GetBytes($"Beatport2Rss.RefreshToken.v1:{sessionId}:{rotationId:D}"));
        return (RefreshToken.Create(WebEncoders.Base64UrlEncode(bytes)), clock.UtcNow.AddSeconds(_options.ExpiresIn));
    }

    public RefreshTokenHash Hash(RefreshToken refreshToken)
    {
        var bytes = Encoding.UTF8.GetBytes(refreshToken.Value);
        var hash = SHA256.HashData(bytes);
        var refreshTokenHash = RefreshTokenHash.Create(hash);

        return refreshTokenHash;
    }
}