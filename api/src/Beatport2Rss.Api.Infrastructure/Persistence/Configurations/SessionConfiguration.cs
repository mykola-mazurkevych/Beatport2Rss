using Beatport2Rss.Api.Domain.Sessions;
using Beatport2Rss.Api.Domain.Users;
using Beatport2Rss.Common.EntityFrameworkCore.Extensions;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Beatport2Rss.Api.Infrastructure.Persistence.Configurations;

internal sealed class SessionConfiguration :
    IEntityTypeConfiguration<Session>
{
    public void Configure(EntityTypeBuilder<Session> builder)
    {
        builder.ToTable(nameof(ApiDbContext.Sessions));

        builder.HasKey(session => session.Id);
        builder.HasRowVerion();

        builder.Property(session => session.CreatedAt)
            .IsRequired();

        builder.Property(session => session.UserId)
            .IsRequired();

        builder.Property(session => session.RefreshTokenHash)
            .HasColumnType("bytea")
            .IsRequired();

        builder.Property(session => session.RefreshTokenExpiresAt)
            .IsRequired();

        builder.Property(session => session.UserAgent)
            .HasMaxLength(Session.UserAgentMaxLength)
            .IsRequired(false);

        builder.Property(session => session.IpAddress)
            .HasMaxLength(Session.IpAddressMaxLength)
            .IsRequired(false);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(session => session.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
