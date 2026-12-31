using Beatport2Rss.Api.Infrastructure.Persistence.Constants;
using Beatport2Rss.Api.Infrastructure.Persistence.QueryModels;
using Beatport2Rss.Common.EntityFrameworkCore.Extensions;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Beatport2Rss.Api.Infrastructure.Persistence.Configurations;

internal sealed class FeedSubscriptionQueryModelConfiguration :
    IEntityTypeConfiguration<FeedSubscriptionQueryModel>
{
    public void Configure(EntityTypeBuilder<FeedSubscriptionQueryModel> builder)
    {
        builder.ToView(ViewNames.FeedSubscriptions);
        builder.HasKey(subscription => new { subscription.FeedId, subscription.SubscriptionId });

        builder.Property(subscription => subscription.FeedId);
        builder.Property(subscription => subscription.SubscriptionId);
        builder.Property(subscription => subscription.UserId);
        builder.Property(subscription => subscription.FeedSlug);
        builder.Property(subscription => subscription.CreatedAt);
        builder.Property(subscription => subscription.Type).IsEnum();
        builder.Property(subscription => subscription.Name);
        builder.Property(subscription => subscription.Slug);
        builder.Property(subscription => subscription.BeatportId);
        builder.Property(subscription => subscription.BeatportSlug);
        builder.Property(subscription => subscription.ImageUri);
        builder.Property(subscription => subscription.Country);
    }
}
