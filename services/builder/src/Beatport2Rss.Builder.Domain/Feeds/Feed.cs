using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Feeds;
using Beatport2Rss.Common.Domain.Interfaces;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Common.Domain.Users;

namespace Beatport2Rss.Builder.Domain.Feeds;

public sealed class Feed :
    IAggregateRoot<FeedId>
{
    private readonly HashSet<FeedSubscription> _subscriptions = [];

    private Feed()
    {
    }

    public FeedId Id { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public UserId UserId { get; private set; }

    public FeedName Name { get; private set; }
    public Slug Slug { get; private set; }

    public AuthorName? AuthorName { get; private set; }
    public string? Description { get; private set; }

    public FeedStatus Status { get; private set; }

    public IReadOnlySet<FeedSubscription> Subscriptions =>
        _subscriptions.AsReadOnly();

    public static Feed Create(
        FeedId id,
        DateTimeOffset createdAt,
        UserId userId,
        FeedName name,
        Slug slug,
        AuthorName? authorName,
        string? description,
        FeedStatus status) =>
        new()
        {
            Id = id,
            CreatedAt = createdAt,
            UserId = userId,
            Name = name,
            Slug = slug,
            AuthorName = authorName,
            Description = description,
            Status = status,
        };

    public void UpdateName(FeedName name) =>
        Name = name;

    public void UpdateSlug(Slug slug) =>
        Slug = slug;

    public void UpdateAuthorName(AuthorName? authorName) =>
        AuthorName = authorName;

    public void UpdateDescription(string? description) =>
        Description = description;

    public void UpdateStatus(FeedStatus status) =>
        Status = status;

    public void AddSubscription(SubscriptionId subscriptionId) =>
        _subscriptions.Add(FeedSubscription.Create(Id, subscriptionId));

    public void RemoveSubscription(SubscriptionId subscriptionId) =>
        _subscriptions.RemoveWhere(subscription => subscription.SubscriptionId == subscriptionId);

    public bool HasSubscription(SubscriptionId subscriptionId) =>
        _subscriptions.Any(subscription => subscription.SubscriptionId == subscriptionId);
}
