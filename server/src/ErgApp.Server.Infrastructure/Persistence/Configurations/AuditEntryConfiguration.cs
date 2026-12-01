using ErgApp.Server.Domain.Auditing;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ErgApp.Server.Infrastructure.Persistence.Configurations;

internal sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.ToTable("AuditEntries");
        builder.HasKey(entry => entry.Id);
        builder.Property(entry => entry.Id).ValueGeneratedNever();
        builder.Property(entry => entry.Action).HasMaxLength(AuditEntry.MaximumActionLength).IsRequired();
        builder.Property(entry => entry.IpAddress).HasMaxLength(AuditEntry.MaximumIpAddressLength);
        builder.Property(entry => entry.Device).HasMaxLength(AuditEntry.MaximumDeviceLength);
        builder.Property(entry => entry.Detail).HasMaxLength(AuditEntry.MaximumDetailLength);
        builder.HasIndex(entry => entry.UserId);
        builder.HasIndex(entry => entry.At);
    }
}
