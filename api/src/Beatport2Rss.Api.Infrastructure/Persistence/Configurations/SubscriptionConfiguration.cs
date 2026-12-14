using Beatport2Rss.Api.Domain.Countries;
using Beatport2Rss.Api.Domain.Subscriptions;
using Beatport2Rss.Api.Domain.Tags;
using Beatport2Rss.Common.Domain.Beatport;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Common.EntityFrameworkCore.Extensions;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Beatport2Rss.Api.Infrastructure.Persistence.Configurations;

internal sealed class SubscriptionConfiguration :
    IEntityTypeConfiguration<Subscription>
{
    public void Configure(EntityTypeBuilder<Subscription> builder)
    {
        builder.ToTable(nameof(ApiDbContext.Subscriptions));

        builder.HasKey(subscription => subscription.Id);

        builder.Property(subscription => subscription.Id)
            .IsRequired()
            .ValueGeneratedOnAdd();

        builder.Property(subscription => subscription.CreatedAt)
            .IsRequired();

        builder.Property(subscription => subscription.Type)
            .IsEnum();

        builder.Property(subscription => subscription.Name)
            .HasMaxLength(SubscriptionName.MaxLength)
            .IsRequired();

        builder.Property(subscription => subscription.Slug)
            .HasMaxLength(Slug.MaxLength)
            .IsRequired();

        builder.Property(subscription => subscription.BeatportId)
            .IsRequired();

        builder.Property(subscription => subscription.BeatportSlug)
            .HasMaxLength(BeatportSlug.MaxLength)
            .IsRequired();

        builder.Property(subscription => subscription.ImageUri)
            .IsUri();

        builder.Property(subscription => subscription.Website)
            .IsUri(required: false);

        builder.Property(subscription => subscription.CountryCode)
            .IsRequired(required: false);

        builder.Property(subscription => subscription.Bio)
            .IsRequired(required: false);

        builder.HasOne<Country>()
            .WithMany()
            .HasForeignKey(subscription => subscription.CountryCode);

        builder.OwnsMany(
            subscription => subscription.Tags,
            navigationBuilder =>
            {
                navigationBuilder.ToTable(nameof(ApiDbContext.SubscriptionTags));

                navigationBuilder.HasKey(subscriptionTag => new { subscriptionTag.SubscriptionId, subscriptionTag.TagId });

                navigationBuilder.Property(subscriptionTag => subscriptionTag.SubscriptionId)
                    .IsRequired();

                navigationBuilder.Property(subscriptionTag => subscriptionTag.TagId)
                    .IsRequired();

                navigationBuilder.Property(subscriptionTag => subscriptionTag.CreatedAt)
                    .IsRequired()
                    .HasDefaultValueSql("CURRENT_TIMESTAMP");

                navigationBuilder
                    .WithOwner()
                    .HasForeignKey(subscriptionTag => subscriptionTag.SubscriptionId);

                navigationBuilder
                    .HasOne<Tag>()
                    .WithMany()
                    .HasForeignKey(subscriptionTag => subscriptionTag.TagId);

                navigationBuilder.HasIndex(subscriptionTag => subscriptionTag.TagId);
            });

        builder.HasIndex(subscription => subscription.Slug)
            .IsUnique();

        builder.HasIndex(subscription => new { BeatportType = subscription.Type, subscription.BeatportId })
            .IsUnique();

        builder.HasIndex(subscription => subscription.BeatportSlug);
    }
}
