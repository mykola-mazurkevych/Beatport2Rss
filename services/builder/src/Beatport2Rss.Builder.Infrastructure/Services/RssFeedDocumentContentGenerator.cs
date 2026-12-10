// ReSharper disable NotAccessedPositionalProperty.Local

using System.Collections.ObjectModel;
using System.Globalization;
using System.Net;
using System.ServiceModel.Syndication;
using System.Text;
using System.Xml;
using System.Xml.Linq;

using Beatport2Rss.Builder.Application.Interfaces.Services;
using Beatport2Rss.Builder.Domain.Common;
using Beatport2Rss.Builder.Domain.Feeds;
using Beatport2Rss.Builder.Domain.Releases;
using Beatport2Rss.Builder.Domain.Subscriptions;
using Beatport2Rss.Builder.Domain.Tags;
using Beatport2Rss.Builder.Domain.Tracks;
using Beatport2Rss.Builder.Infrastructure.Extensions;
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

    private async Task<ReadOnlyCollection<SyndicationItem>> GenerateItemsAsync(
        Feed feed,
        IEnumerable<Release> releases,
        IEnumerable<Subscription> subscriptions,
        IEnumerable<Tag> tags,
        CancellationToken cancellationToken)
    {
        var feedSubscriptionIds = feed.Subscriptions.Select(subscription => subscription.SubscriptionId).ToHashSet().AsReadOnly();
        var subscriptionsMap = subscriptions.ToDictionary(subscription => subscription.Id).AsReadOnly();
        var tagsMap = tags.ToDictionary(tag => tag.Id).AsReadOnly();

        var template = await templateLoader.LoadAsync<RssFeedHtmlData>(HtmlTemplateResourceName, cancellationToken);

        List<SyndicationItem> syndicationItems = [];

        foreach (var release in releases)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var syndicationItem = BuildSyndicationItem(template, feed, feedSubscriptionIds, subscriptionsMap, tagsMap, release);
            syndicationItems.Add(syndicationItem);
        }

        return syndicationItems.AsReadOnly();
    }

    private static SyndicationItem BuildSyndicationItem(
        RenderableTemplate template,
        Feed feed,
        IReadOnlySet<SubscriptionId> feedSubscriptionIds,
        IReadOnlyDictionary<SubscriptionId, Subscription> subscriptionsMap,
        IReadOnlyDictionary<TagId, Tag> tagsMap,
        Release release)
    {
        var displayArtistName = GetDisplayArtistName(release.Tracks, subscriptionsMap);
        var title = $"{displayArtistName} - {release.Name.Value}";
        var html = BuildHtmlContent(template, release, title, displayArtistName, subscriptionsMap, tagsMap);
        var item = new SyndicationItem
        {
            Id = $"{feed.Id}/{release.Id}",
            Title = new TextSyndicationContent(title),
            Content = SyndicationContent.CreateHtmlContent(html),
            PublishDate = release.CreatedAt,
        };
        item.ElementExtensions.Add(new XElement(
            XName.Get("thumbnail", "http://search.yahoo.com/mrss/"),
            new XAttribute("url", release.ImageUri.AbsoluteUri)));
        item.Links.Add(SyndicationLink.CreateAlternateLink(release.BeatportUri));

        var categorySubscriptionIds = release.Artists
            .Select(artist => artist.ArtistId)
            .Append(release.LabelId)
            .Where(feedSubscriptionIds.Contains)
            .Distinct();
        foreach (var subscriptionId in categorySubscriptionIds)
        {
            var subscription = GetSubscription(subscriptionsMap, subscriptionId);
            item.Categories.Add(new SyndicationCategory(subscription.Name.Value));
        }

        return item;
    }

    private static string GetDisplayArtistName(
        IReadOnlyCollection<Track> tracks,
        IReadOnlyDictionary<SubscriptionId, Subscription> subscriptionsById)
    {
        var orderedTracks = tracks
            .OrderBy(track => track.Number)
            .ToArray();
        if (orderedTracks.Length == 0)
        {
            throw new InvalidOperationException("Release has no tracks.");
        }

        var commonArtistIds = orderedTracks[0].Artists
            .Where(artist => artist.Type == ArtistType.Artist)
            .Select(artist => artist.ArtistId)
            .ToHashSet();
        foreach (var track in orderedTracks.Skip(1))
        {
            var trackArtistIds = track.Artists
                .Where(artist => artist.Type == ArtistType.Artist)
                .Select(artist => artist.ArtistId);
            commonArtistIds.IntersectWith(trackArtistIds);
        }

        var commonArtistNames = commonArtistIds
            .Select(artistId => GetSubscription(subscriptionsById, artistId).Name.Value)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase);

        return commonArtistIds.Count == 0
            ? "VA"
            : string.Join(", ", commonArtistNames);
    }

    private static string BuildHtmlContent(
        RenderableTemplate template,
        Release release,
        string title,
        string displayArtistName,
        IReadOnlyDictionary<SubscriptionId, Subscription> subscriptionsById,
        IReadOnlyDictionary<TagId, Tag> tagsById)
    {
        var label = GetSubscription(subscriptionsById, release.LabelId, SubscriptionType.Label);
        var releaseArtists = release.Artists
            .Select(artist => (artist.Type, Subscription: GetArtistSubscription(subscriptionsById, artist.ArtistId, artist.Type)))
            .ToArray();
        var includeTrackArtistNames = releaseArtists
            .Any(artist => artist.Type == ArtistType.Artist &&
                release.Tracks.Any(track => track.Artists.All(trackArtist => trackArtist.ArtistId != artist.Subscription.Id)));
        var artistDetails = releaseArtists
            .Where(artist => artist.Type == ArtistType.Artist)
            .Select(artist => $"{WebUtility.HtmlEncode(artist.Subscription.Name.Value)} {FormatTags([artist.Subscription], tagsById)}".Trim());
        var releaseDate = release.ReleaseDate.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture);
        var searchQuery = $"{(displayArtistName == "VA" ? string.Empty : displayArtistName)} {release.Name.Value}".Trim();
        var encodedSearchQuery = WebUtility.HtmlEncode(WebUtility.UrlEncode(searchQuery));

        var templateData = new RssFeedHtmlData(
            Title: WebUtility.HtmlEncode(title),
            ImageUri: WebUtility.HtmlEncode(release.ImageUri.ToString()),
            ArtistDetails: string.Join(", ", artistDetails),
            ReleaseName: WebUtility.HtmlEncode(release.Name.Value),
            LabelName: WebUtility.HtmlEncode(label.Name.Value),
            LabelTags: FormatTags([label], tagsById),
            CatalogNumber: WebUtility.HtmlEncode(release.CatalogNumber.Value),
            ReleaseDate: releaseDate,
            Tracks: BuildTracklist(release.Tracks, includeTrackArtistNames, subscriptionsById, tagsById),
            EncodedSearchQuery: encodedSearchQuery);

        return template.Render(templateData);
    }

    private static ReadOnlyCollection<RssFeedTrackHtmlData> BuildTracklist(
        IReadOnlyCollection<Track> tracks,
        bool includeTrackArtistNames,
        IReadOnlyDictionary<SubscriptionId, Subscription> subscriptionsById,
        IReadOnlyDictionary<TagId, Tag> tagsById)
    {
        List<RssFeedTrackHtmlData> tracklist = [];
        foreach (var track in tracks.OrderBy(track => track.Number))
        {
            var trackArtists = track.Artists
                .Select(artist => (artist.Type, Subscription: GetSubscription(subscriptionsById, artist.ArtistId)))
                .ToArray();
            var trackArtistNames = includeTrackArtistNames
                ? string.Join(", ", trackArtists
                    .Where(artist => artist.Type == ArtistType.Artist)
                    .Select(artist => artist.Subscription.Name.Value)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Order(StringComparer.OrdinalIgnoreCase))
                : string.Empty;
            var trackTags = trackArtists
                .Where(artist => artist.Type == ArtistType.Remixer || (includeTrackArtistNames && artist.Type == ArtistType.Artist))
                .Select(artist => artist.Subscription);
            var formattedTags = FormatTags(trackTags, tagsById);
            var formattedLength = track.Length.Hours == 0
                ? track.Length.ToString(@"mm\:ss", CultureInfo.InvariantCulture)
                : track.Length.ToString("c", CultureInfo.InvariantCulture);
            tracklist.Add(new RssFeedTrackHtmlData(
                Number: track.Number.ToString("D2", CultureInfo.InvariantCulture),
                IncludeArtistNames: includeTrackArtistNames,
                ArtistNames: WebUtility.HtmlEncode(trackArtistNames),
                Name: WebUtility.HtmlEncode(track.Name.Value),
                MixName: WebUtility.HtmlEncode(track.MixName.Value),
                Tags: formattedTags,
                Length: formattedLength));
        }

        return tracklist.AsReadOnly();
    }

    private static Subscription GetSubscription(
        IReadOnlyDictionary<SubscriptionId, Subscription> subscriptionsById,
        SubscriptionId subscriptionId,
        SubscriptionType? expectedType = null)
    {
        if (!subscriptionsById.TryGetValue(subscriptionId, out var subscription))
        {
            throw new InvalidOperationException($"Subscription {subscriptionId} is missing.");
        }

        if (expectedType is not null && subscription.Type != expectedType)
        {
            throw new InvalidOperationException($"Subscription {subscriptionId} must be of type {expectedType}.");
        }

        return subscription;
    }

    private static Subscription GetArtistSubscription(
        IReadOnlyDictionary<SubscriptionId, Subscription> subscriptionsById,
        SubscriptionId artistId,
        ArtistType type)
    {
        if (type is not (ArtistType.Artist or ArtistType.Remixer))
        {
            throw new InvalidOperationException($"Artist {artistId} has an invalid type {type}.");
        }

        return GetSubscription(subscriptionsById, artistId, SubscriptionType.Artist);
    }

    private static string FormatTags(IEnumerable<Subscription> subscriptions, IReadOnlyDictionary<TagId, Tag> tagsById)
    {
        var formattedTags = subscriptions
            .SelectMany(subscription => subscription.Tags)
            .Select(subscriptionTag => subscriptionTag.TagId)
            .Where(tagsById.ContainsKey)
            .Select(tagId => tagsById[tagId].Name.Value)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .Select(name => $"[{WebUtility.HtmlEncode(name)}]");

        return string.Join(", ", formattedTags);
    }

    private sealed record RssFeedHtmlData(
        string Title,
        string ImageUri,
        string ArtistDetails,
        string ReleaseName,
        string LabelName,
        string LabelTags,
        string CatalogNumber,
        string ReleaseDate,
        IReadOnlyCollection<RssFeedTrackHtmlData> Tracks,
        string EncodedSearchQuery);

    private sealed record RssFeedTrackHtmlData(
        string Number,
        bool IncludeArtistNames,
        string ArtistNames,
        string Name,
        string MixName,
        string Tags,
        string Length);
}