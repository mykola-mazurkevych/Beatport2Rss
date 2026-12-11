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
        var subscriptionsMap = subscriptions.ToDictionary(subscription => subscription.Id).AsReadOnly();
        var tagsMap = tags.ToDictionary(tag => tag.Id).AsReadOnly();

        var template = await templateLoader.LoadAsync<RssFeedHtmlData>(HtmlTemplateResourceName, cancellationToken);

        List<SyndicationItem> syndicationItems = [];

        foreach (var release in releases)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var syndicationItem = BuildSyndicationItem(template, feed, subscriptionsMap, tagsMap, release);
            syndicationItems.Add(syndicationItem);
        }

        return syndicationItems.AsReadOnly();
    }

    private static SyndicationItem BuildSyndicationItem(
        RenderableTemplate template,
        Feed feed,
        ReadOnlyDictionary<SubscriptionId, Subscription> subscriptionsMap,
        ReadOnlyDictionary<TagId, Tag> tagsMap,
        Release release)
    {
        var releaseArtist = release.GetReleaseArtists(subscriptionsMap);
        var htmlContent = BuildHtmlContent(template, release, releaseArtist, subscriptionsMap, tagsMap);
        var item = new SyndicationItem
        {
            Id = $"{feed.Id}/{release.Id}",
            Title = new TextSyndicationContent(release.GetTitle(subscriptionsMap)),
            Content = SyndicationContent.CreateHtmlContent(htmlContent),
            PublishDate = release.CreatedAt,
        };
        item.ElementExtensions.Add(new XElement(XName.Get("thumbnail", "http://search.yahoo.com/mrss/"), new XAttribute("url", release.ImageUri.AbsoluteUri)));
        item.Links.Add(SyndicationLink.CreateAlternateLink(release.BeatportUri));

        foreach (var subscription in release.GetFeedSubscriptions(feed, subscriptionsMap))
        {
            item.Categories.Add(new SyndicationCategory(subscription.Name.Value));
        }

        return item;
    }

    private static string BuildHtmlContent(
        RenderableTemplate template,
        Release release,
        string releaseArtist,
        ReadOnlyDictionary<SubscriptionId, Subscription> subscriptionsMap,
        ReadOnlyDictionary<TagId, Tag> tagsById)
    {
        var label = subscriptionsMap[release.LabelId];
        var releaseArtists = release.Artists
            .Select(artist => (artist.Type, Subscription: subscriptionsMap[artist.ArtistId]))
            .ToArray();
        var includeTrackArtistNames = releaseArtists
            .Any(artist => artist.Type == ArtistType.Artist &&
                release.Tracks.Any(track => track.Artists.All(trackArtist => trackArtist.ArtistId != artist.Subscription.Id)));
        var artistDetails = releaseArtists
            .Where(artist => artist.Type == ArtistType.Artist)
            .Select(artist => $"{WebUtility.HtmlEncode(artist.Subscription.Name.Value)} {artist.Subscription.FormatTags(tagsById)}".Trim());
        var releaseDate = release.ReleaseDate.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture);
        var searchQuery = $"{(releaseArtist == ReleaseExtensions.VariousArtists ? string.Empty : releaseArtist)} {release.Name.Value}".Trim();
        var encodedSearchQuery = WebUtility.HtmlEncode(WebUtility.UrlEncode(searchQuery));

        var templateData = new RssFeedHtmlData(
            Title: WebUtility.HtmlEncode(release.GetTitle(subscriptionsMap)),
            ImageUri: WebUtility.HtmlEncode(release.ImageUri.ToString()),
            ArtistDetails: string.Join(", ", artistDetails),
            ReleaseName: WebUtility.HtmlEncode(release.Name.Value),
            LabelName: WebUtility.HtmlEncode(label.Name.Value),
            LabelTags: label.FormatTags(tagsById),
            CatalogNumber: WebUtility.HtmlEncode(release.CatalogNumber.Value),
            ReleaseDate: releaseDate,
            Tracks: BuildTracklist(release.Tracks, includeTrackArtistNames, subscriptionsMap, tagsById),
            EncodedSearchQuery: encodedSearchQuery);

        return template.Render(templateData);
    }

    private static ReadOnlyCollection<RssFeedTrackHtmlData> BuildTracklist(
        IReadOnlyCollection<Track> tracks,
        bool includeTrackArtistNames,
        ReadOnlyDictionary<SubscriptionId, Subscription> subscriptionsById,
        ReadOnlyDictionary<TagId, Tag> tagsById)
    {
        List<RssFeedTrackHtmlData> tracklist = [];
        foreach (var track in tracks.OrderBy(track => track.Number))
        {
            var trackArtists = track.Artists
                .Select(artist => (artist.Type, Subscription: subscriptionsById[artist.ArtistId]))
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
            var formattedTags = trackTags.FormatTags(tagsById);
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