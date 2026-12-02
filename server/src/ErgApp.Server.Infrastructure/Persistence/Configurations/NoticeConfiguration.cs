using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Inbox;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ErgApp.Server.Infrastructure.Persistence.Configurations;

internal sealed class NoticeConfiguration : IEntityTypeConfiguration<Notice>
{
    public void Configure(EntityTypeBuilder<Notice> builder)
    {
        builder.ToTable("Notices");
        builder.HasKey(notice => notice.Id);
        builder.Property(notice => notice.Id).ValueGeneratedNever();
        builder.Property(notice => notice.Title).HasMaxLength(Notice.MaximumTitleLength);
        builder.Ignore(notice => notice.IsRead);
        builder.HasOne<UserAccount>().WithMany().HasForeignKey(notice => notice.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(notice => new { notice.UserId, notice.CreatedAt });
    }
}
