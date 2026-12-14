// ReSharper disable UnusedMember.Global

using System.Net;

using Beatport2Rss.Builder.Domain.Subscriptions;
using Beatport2Rss.Builder.Domain.Tags;
using Beatport2Rss.Builder.Infrastructure.Extensions;
using Beatport2Rss.Common.Domain.Tags;

namespace Beatport2Rss.Builder.Infrastructure.Models;

internal sealed class EncodedSubscription(
    Subscription subscription,
    IReadOnlyDictionary<TagId, Tag> tags)
{
    public string Name => WebUtility.HtmlEncode(subscription.Name.Value);

    public string Tags => subscription.GetTags(tags);
}
