using Beatport2Rss.Api.Domain.Countries;
using Beatport2Rss.Api.Domain.UserPlans;
using Beatport2Rss.Api.Domain.Users;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.EntityFrameworkCore.Extensions;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Beatport2Rss.Api.Infrastructure.Persistence.Configurations;

internal sealed class UserConfiguration :
    IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable(nameof(ApiDbContext.Users));

        builder.HasKey(user => user.Id);

        builder.HasRowVerion();

        builder.Property(user => user.Id)
            .IsRequired();

        builder.Property(user => user.UserPlanId)
            .IsRequired();

        builder.Property(user => user.CreatedAt)
            .IsRequired();

        builder.Property(user => user.EmailAddress)
            .HasMaxLength(EmailAddress.MaxLength)
            .IsRequired();

        builder.Property(user => user.PasswordHash)
            .HasMaxLength(PasswordHash.MaxLength)
            .IsRequired();

        builder.Property(user => user.FirstName)
            .HasMaxLength(User.NameLength)
            .IsRequired(false);

        builder.Property(user => user.LastName)
            .HasMaxLength(User.NameLength)
            .IsRequired(false);

        builder.Property(user => user.Status)
            .IsEnum();

        builder.Property(user => user.CountryCode)
            .IsRequired(false);

        builder.HasOne<Country>()
            .WithMany()
            .HasForeignKey(user => user.CountryCode);

        builder.HasOne<UserPlan>()
            .WithMany()
            .HasForeignKey(user => user.UserPlanId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(user => user.EmailAddress)
            .IsUnique();
    }
}
