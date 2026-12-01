using ErgApp.Server.Domain.Notifications;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ErgApp.Server.Infrastructure.Persistence.Configurations;

internal sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.ToTable("Notifications");
        builder.HasKey(notification => notification.Id);
        builder.Property(notification => notification.Id).ValueGeneratedNever();
        builder.Property(notification => notification.Recipient).HasMaxLength(Notification.MaximumRecipientLength).IsRequired();
        builder.Property(notification => notification.Kind).HasMaxLength(Notification.MaximumKindLength).IsRequired();
        builder.Property(notification => notification.Language).HasMaxLength(Notification.MaximumLanguageLength).IsRequired();
        builder.Property(notification => notification.Data).HasMaxLength(Notification.MaximumDataLength);
        builder.Property(notification => notification.LastError).HasMaxLength(Notification.MaximumErrorLength);
        builder.Property(notification => notification.Version).IsConcurrencyToken();
        builder.HasIndex(notification => notification.Status);
        builder.HasIndex(notification => notification.UserId);
    }
}
