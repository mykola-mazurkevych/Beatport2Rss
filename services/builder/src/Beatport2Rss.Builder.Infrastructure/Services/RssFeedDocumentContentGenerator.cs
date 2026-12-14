using System.Collections.ObjectModel;
using System.ServiceModel.Syndication;
using System.Text;
using System.Xml;
using System.Xml.Linq;

using Beatport2Rss.Builder.Application.Interfaces.Services;
using Beatport2Rss.Builder.Domain.Feeds;
using Beatport2Rss.Builder.Domain.Releases;
using Beatport2Rss.Builder.Domain.Subscriptions;
using Beatport2Rss.Builder.Domain.Tags;
using Beatport2Rss.Builder.Infrastructure.Extensions;
using Beatport2Rss.Builder.Infrastructure.Models;
using Beatport2Rss.Builder.Infrastructure.Options;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Common.Domain.Tags;
using Beatport2Rss.Common.Scriban.Interfaces;
using Beatport2Rss.Common.Scriban.Models;

using Microsoft.Extensions.Options;

namespace Beatport2Rss.Builder.Infrastructure.Services;

internal sealed class RssFeedDocumentContentGenerator(
    IOptions<RssFeedOptions> rssFeedOptions,
    ITemplateLoader templateLoader) :
    IRssFeedDocumentContentGenerator
{
    private const string HtmlTemplateResourceName = "Beatport2Rss.Builder.Infrastructure.Templates.RssFeedItem.html.scriban";

    private readonly RssFeedOptions _rssFeedOptions = rssFeedOptions.Value;

    public async Task<string> GenerateAsync(
        Feed feed,
        IEnumerable<Release> releases,
        IEnumerable<Subscription> subscriptions,
        IEnumerable<Tag> tags,
        CancellationToken cancellationToken = default)
    {
        var syndicationItems = await GenerateItemsAsync(feed, releases, subscriptions, tags, cancellationToken);
        var syndicationFeed = SyndicationFeed.FromFeed(feed)
            .WithWebsite(_rssFeedOptions.Website)
            .WithItems(syndicationItems);

        var writerSettings = new XmlWriterSettings
        {
            Async = true,
            Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            Indent = true,
        };
        await using var memoryStream = new MemoryStream();
        await using var xmlWriter = XmlWriter.Create(memoryStream, writerSettings);

        new Rss20FeedFormatter(syndicationFeed).WriteTo(xmlWriter);
        await xmlWriter.FlushAsync();

        return Encoding.UTF8.GetString(memoryStream.ToArray());
    }

    private static SyndicationItem BuildSyndicationItem(
        RenderableTemplate template,
        Feed feed,
        ReadOnlyDictionary<SubscriptionId, Subscription> subscriptions,
        ReadOnlyDictionary<TagId, Tag> tags,
        Release release)
    {
        var htmlModel = new EncodedRelease(release, subscriptions, tags);
        var item = new SyndicationItem
        {
            Id = $"{feed.Id}/{release.Id}",
            Title = new TextSyndicationContent(release.Name.Value),
            Content = SyndicationContent.CreateHtmlContent(template.Render(htmlModel)),
            PublishDate = release.CreatedAt,
        };
        item.ElementExtensions.Add(new XElement(XName.Get("thumbnail", "http://search.yahoo.com/mrss/"), new XAttribute("url", release.ImageUri.AbsoluteUri)));
        item.Links.Add(SyndicationLink.CreateAlternateLink(release.BeatportUri));

        foreach (var subscription in release.GetFeedSubscriptions(feed, subscriptions))
        {
            item.Categories.Add(new SyndicationCategory(subscription.Name.Value));
        }

        return item;
    }

    private async Task<ReadOnlyCollection<SyndicationItem>> GenerateItemsAsync(
        Feed feed,
        IEnumerable<Release> releases,
        IEnumerable<Subscription> subscriptions,
        IEnumerable<Tag> tags,
        CancellationToken cancellationToken)
    {
        var subscriptionsMap = subscriptions.ToDictionary(subscription => subscription.Id).AsReadOnly();
        var tagsMap = tags.Where(tag => tag.UserId == feed.UserId).ToDictionary(tag => tag.Id).AsReadOnly();

        var template = await templateLoader.LoadAsync<EncodedRelease>(HtmlTemplateResourceName, cancellationToken);

        List<SyndicationItem> syndicationItems = [];

        foreach (var release in releases)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var syndicationItem = BuildSyndicationItem(template, feed, subscriptionsMap, tagsMap, release);
            syndicationItems.Add(syndicationItem);
        }

        return syndicationItems.AsReadOnly();
    }
}
