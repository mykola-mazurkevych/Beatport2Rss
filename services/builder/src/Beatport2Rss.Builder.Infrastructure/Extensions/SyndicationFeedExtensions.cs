using System.ServiceModel.Syndication;
using System.Xml.Linq;

using Beatport2Rss.Builder.Domain.Feeds;

namespace Beatport2Rss.Builder.Infrastructure.Extensions;

internal static class SyndicationFeedExtensions
{
    extension(SyndicationFeed)
    {
        public static SyndicationFeed FromFeed(Feed feed)
        {
            var syndicationFeed = new SyndicationFeed
            {
                Id = feed.Id.ToString(),
                Title = new TextSyndicationContent(feed.Name.Value),
            };

            if (feed.AuthorName is not null)
            {
                syndicationFeed.ElementExtensions.Add(new XElement(XName.Get("creator", "http://purl.org/dc/elements/1.1/"), feed.AuthorName.Value));
            }

            if (!string.IsNullOrEmpty(feed.Description))
            {
                syndicationFeed.Description = new TextSyndicationContent(feed.Description);
            }

            return syndicationFeed;
        }
    }

    extension(SyndicationFeed syndicationFeed)
    {
        public SyndicationFeed WithWebsite(Uri website)
        {
            syndicationFeed.Links.Add(SyndicationLink.CreateAlternateLink(website));

            return syndicationFeed;
        }

        public SyndicationFeed WithItems(IEnumerable<SyndicationItem> syndicationItems)
        {
            syndicationFeed.Items = [.. syndicationItems];

            return syndicationFeed;
        }
    }
}
