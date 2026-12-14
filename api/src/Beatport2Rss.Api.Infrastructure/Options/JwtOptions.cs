namespace Beatport2Rss.Api.Infrastructure.Options;

public sealed record JwtOptions
{
    public const string RefreshScheme = "SessionRefresh";

    public required string Issuer { get; init; }
    public required string Audience { get; init; }
    public required string SigningKey { get; init; }
    public required int ExpiresIn { get; init; }
}
