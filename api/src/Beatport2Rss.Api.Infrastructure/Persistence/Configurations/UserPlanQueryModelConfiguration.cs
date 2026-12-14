using Beatport2Rss.Api.Infrastructure.Persistence.Constants;
using Beatport2Rss.Api.Infrastructure.Persistence.QueryModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Beatport2Rss.Api.Infrastructure.Persistence.Configurations;

internal sealed class UserPlanQueryModelConfiguration : IEntityTypeConfiguration<UserPlanQueryModel>
{
    public void Configure(EntityTypeBuilder<UserPlanQueryModel> builder)
    {
        builder.ToView(ViewNames.UserPlans);

        builder.HasKey(plan => plan.Id);

        builder.Property(plan => plan.Id);
        builder.Property(plan => plan.Name);
        builder.Property(plan => plan.MaxFeedsPerUser);
        builder.Property(plan => plan.MaxSubscriptionsPerFeed);
        builder.Property(plan => plan.IsHidden);
        builder.Property(plan => plan.CreatedAt);
    }
}
