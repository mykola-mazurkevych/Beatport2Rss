using System.Net;

using Beatport2Rss.Builder.Domain.Subscriptions;
using Beatport2Rss.Builder.Domain.Tags;
using Beatport2Rss.Common.Domain.Tags;

namespace Beatport2Rss.Builder.Infrastructure.Extensions;

internal static class SubscriptionExtensions
{
    extension(Subscription subscription)
    {
        public string FormatTags(IReadOnlyDictionary<TagId, Tag> tags) =>
            new List<Subscription> { subscription }.FormatTags(tags);
    }

    extension(IEnumerable<Subscription> subscriptions)
    {
        public string FormatTags(IReadOnlyDictionary<TagId, Tag> tags) =>
            string.Join(
                separator: ", ",
                subscriptions
                    .SelectMany(subscription => subscription.Tags)
                    .Select(subscriptionTag => subscriptionTag.TagId)
                    .Where(tags.ContainsKey)
                    .Select(tagId => tags[tagId].Name.Value)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Order(StringComparer.OrdinalIgnoreCase)
                    .Select(name => $"[{WebUtility.HtmlEncode(name)}]"));
    }
}