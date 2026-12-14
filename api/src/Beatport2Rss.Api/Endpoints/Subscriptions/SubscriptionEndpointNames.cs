namespace Beatport2Rss.Api.Endpoints.Subscriptions;

internal static class SubscriptionEndpointNames
{
    public const string Create = $"{Prefix}{nameof(Create)}";
    public const string List = $"{Prefix}{nameof(List)}";
    public const string CreateTag = $"{Prefix}{nameof(CreateTag)}";
    public const string DeleteTag = $"{Prefix}{nameof(DeleteTag)}";
    public const string DeleteTags = $"{Prefix}{nameof(DeleteTags)}";
    public const string Get = $"{Prefix}{nameof(Get)}";

    private const string Prefix = "Subscription";
}
