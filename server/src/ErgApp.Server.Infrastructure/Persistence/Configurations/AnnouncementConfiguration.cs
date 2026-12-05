using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Announcements;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ErgApp.Server.Infrastructure.Persistence.Configurations;

internal sealed class AnnouncementConfiguration : IEntityTypeConfiguration<Announcement>
{
    public void Configure(EntityTypeBuilder<Announcement> builder)
    {
        builder.ToTable("Announcements");
        builder.HasKey(announcement => announcement.Id);
        builder.Property(announcement => announcement.Id).ValueGeneratedNever();
        builder.Property(announcement => announcement.Title).HasMaxLength(Announcement.MaximumTitleLength).IsRequired();
        builder.Property(announcement => announcement.Text).HasMaxLength(Announcement.MaximumTextLength);
        builder.HasOne<Box>().WithMany().HasForeignKey(announcement => announcement.BoxId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(announcement => new { announcement.BoxId, announcement.ExpiresAt });
    }
}
