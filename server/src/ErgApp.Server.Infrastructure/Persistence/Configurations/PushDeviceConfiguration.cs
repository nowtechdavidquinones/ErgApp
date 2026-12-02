using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Inbox;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ErgApp.Server.Infrastructure.Persistence.Configurations;

/// <summary>A phone's push token goes with its session (and the session with its account).</summary>
internal sealed class PushDeviceConfiguration : IEntityTypeConfiguration<PushDevice>
{
    public void Configure(EntityTypeBuilder<PushDevice> builder)
    {
        builder.ToTable("PushDevices");
        builder.HasKey(device => device.Id);
        builder.Property(device => device.Id).ValueGeneratedNever();
        builder.Property(device => device.Token).HasMaxLength(PushDevice.MaximumTokenLength).IsUnicode(false);
        builder.Property(device => device.Language).HasMaxLength(PushDevice.MaximumLanguageLength);
        builder.HasOne<Session>().WithMany().HasForeignKey(device => device.SessionId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(device => device.SessionId).IsUnique();
        builder.HasIndex(device => device.Token).IsUnique();
        builder.HasIndex(device => device.UserId);
    }
}
