using Beatport2Rss.Builder.Domain.Feeds;
using Beatport2Rss.Builder.Domain.Genres;
using Beatport2Rss.Builder.Domain.Releases;
using Beatport2Rss.Builder.Domain.Subscriptions;
using Beatport2Rss.Builder.Domain.Tags;
using Beatport2Rss.Builder.Domain.Tracks;
using Beatport2Rss.Builder.Domain.Users;
using Beatport2Rss.Builder.Infrastructure.Persistence.QueryModels;
using Beatport2Rss.Common.EntityFrameworkCore.Extensions;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;

using Microsoft.EntityFrameworkCore;

namespace Beatport2Rss.Builder.Infrastructure.Persistence;

internal sealed class BuilderDbContext(DbContextOptions<BuilderDbContext> options) :
    DbContext(options),
    IBeatport2RssDbContext
{
    public static string Schema => "builder";

    public DbSet<Feed> Feeds => Set<Feed>();
    public DbSet<FeedSubscription> FeedSubscriptions => Set<FeedSubscription>();
    public DbSet<Genre> Genres => Set<Genre>();
    public DbSet<Release> Releases => Set<Release>();
    public DbSet<ReleaseArtist> ReleaseArtists => Set<ReleaseArtist>();
    public DbSet<RssFeedDocument> RssFeedDocuments => Set<RssFeedDocument>();
    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<SubscriptionTag> SubscriptionTags => Set<SubscriptionTag>();
    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<Track> Tracks => Set<Track>();
    public DbSet<TrackArtist> TrackArtists => Set<TrackArtist>();
    public DbSet<User> Users => Set<User>();

    public DbSet<RssFeedDocumentQueryModel> RssFeedDocumentQueryModels => Set<RssFeedDocumentQueryModel>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.ConfigureConversions();

        base.ConfigureConventions(configurationBuilder);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(BuilderDbContext).Assembly);

        base.OnModelCreating(modelBuilder);
    }
}
