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
        var bytes = HKDF.DeriveKey(
            HashAlgorithmName.SHA256,
            ikm: Encoding.UTF8.GetBytes(_options.RotationKey),
            outputLength: RefreshTokenOptions.RotationKeyMinLength,
            salt: Encoding.UTF8.GetBytes(current.Value),
            info: Encoding.UTF8.GetBytes($"Beatport2Rss.RefreshToken:{sessionId}:{rotationId:D}"));
        var encoded = WebEncoders.Base64UrlEncode(bytes);
        var refreshToken = RefreshToken.Create(encoded);

        var expiresAt = clock.UtcNow.AddSeconds(_options.ExpiresIn);

        return (refreshToken, expiresAt);
    }

    public RefreshTokenHash Hash(RefreshToken refreshToken)
    {
        var bytes = Encoding.UTF8.GetBytes(refreshToken.Value);
        var hash = SHA256.HashData(bytes);
        var refreshTokenHash = RefreshTokenHash.Create(hash);

        return refreshTokenHash;
    }
}
