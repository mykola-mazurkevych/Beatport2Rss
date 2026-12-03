namespace Beatport2Rss.Api.Endpoints.EmailConfirmations;

internal static class EmailConfirmationEndpointNames
{
    private const string Prefix = "EmailConfirmation";

    public const string Get = $"{Prefix}{nameof(Get)}";
    public const string Create = $"{Prefix}{nameof(Create)}";
    public const string Confirm = $"{Prefix}{nameof(Confirm)}";
}