using Beatport2Rss.Api.Domain.UserPlans;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Beatport2Rss.Api.Infrastructure.Persistence.Configurations;

internal sealed class UserPlanConfiguration :
    IEntityTypeConfiguration<UserPlan>
{
    public void Configure(EntityTypeBuilder<UserPlan> builder)
    {
        builder.ToTable(nameof(ApiDbContext.UserPlans));

        builder.HasKey(userPlan => userPlan.Id);

        builder.Property(userPlan => userPlan.Id)
            .IsRequired();

        builder.Property(userPlan => userPlan.CreatedAt)
            .IsRequired();

        builder.Property(userPlan => userPlan.Name)
            .HasMaxLength(UserPlanName.MaxLength)
            .IsRequired();

        builder.Property(userPlan => userPlan.MaxFeedsPerUser)
            .IsRequired(false);

        builder.Property(userPlan => userPlan.MaxSubscriptionsPerFeed)
            .IsRequired(false);

        builder.Property(userPlan => userPlan.IsHidden)
            .IsRequired();
    }
}
