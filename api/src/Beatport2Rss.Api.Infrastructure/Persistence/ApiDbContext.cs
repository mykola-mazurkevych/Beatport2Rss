using Beatport2Rss.Api.Domain.Countries;
using Beatport2Rss.Api.Domain.EmailConfirmations;
using Beatport2Rss.Api.Domain.Feeds;
using Beatport2Rss.Api.Domain.Sessions;
using Beatport2Rss.Api.Domain.Subscriptions;
using Beatport2Rss.Api.Domain.Tags;
using Beatport2Rss.Api.Domain.UserPlans;
using Beatport2Rss.Api.Domain.Users;
using Beatport2Rss.Api.Infrastructure.Persistence.QueryModels;
using Beatport2Rss.Common.EntityFrameworkCore.Extensions;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;

using Microsoft.EntityFrameworkCore;

namespace Beatport2Rss.Api.Infrastructure.Persistence;

internal sealed class ApiDbContext(DbContextOptions<ApiDbContext> options) :
    DbContext(options),
    IBeatport2RssDbContext
{
    public static string Schema => "api";

    public DbSet<Country> Countries => Set<Country>();
    public DbSet<EmailConfirmation> EmailConfirmations => Set<EmailConfirmation>();
    public DbSet<Feed> Feeds => Set<Feed>();
    public DbSet<FeedSubscription> FeedSubscriptions => Set<FeedSubscription>();
    public DbSet<Session> Sessions => Set<Session>();
    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<SubscriptionTag> SubscriptionTags => Set<SubscriptionTag>();
    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<User> Users => Set<User>();
    public DbSet<UserPlan> UserPlans => Set<UserPlan>();

    public DbSet<EmailConfirmationQueryModel> EmailConfirmationQueryModels => Set<EmailConfirmationQueryModel>();
    public DbSet<FeedQueryModel> FeedQueryModels => Set<FeedQueryModel>();
    public DbSet<FeedSubscriptionQueryModel> FeedSubscriptionQueryModels => Set<FeedSubscriptionQueryModel>();
    public DbSet<SessionQueryModel> SessionQueryModels => Set<SessionQueryModel>();
    public DbSet<SubscriptionQueryModel> SubscriptionQueryModels => Set<SubscriptionQueryModel>();
    public DbSet<SubscriptionTagQueryModel> SubscriptionTagQueryModels => Set<SubscriptionTagQueryModel>();
    public DbSet<TagQueryModel> TagQueryModels => Set<TagQueryModel>();
    public DbSet<UserPlanQueryModel> UserPlanQueryModels => Set<UserPlanQueryModel>();
    public DbSet<UserQueryModel> UserQueryModels => Set<UserQueryModel>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.ConfigureConversions();

        base.ConfigureConventions(configurationBuilder);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ApiDbContext).Assembly);

        base.OnModelCreating(modelBuilder);
    }
}
