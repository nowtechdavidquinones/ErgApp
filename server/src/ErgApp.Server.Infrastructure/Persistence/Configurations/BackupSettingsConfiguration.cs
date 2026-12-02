using ErgApp.Server.Domain.Platform;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ErgApp.Server.Infrastructure.Persistence.Configurations;

internal sealed class BackupSettingsConfiguration : IEntityTypeConfiguration<BackupSettings>
{
    public void Configure(EntityTypeBuilder<BackupSettings> builder)
    {
        builder.ToTable("BackupSettings");
        builder.HasKey(settings => settings.Id);
        builder.Property(settings => settings.Id).ValueGeneratedNever();
        builder.Property(settings => settings.Address).HasMaxLength(BackupSettings.MaximumAddressLength);
        builder.Property(settings => settings.User).HasMaxLength(BackupSettings.MaximumUserLength);
        builder.Property(settings => settings.ProtectedSecret).HasMaxLength(2 * BackupSettings.MaximumSecretLength);
        builder.Property(settings => settings.Path).HasMaxLength(BackupSettings.MaximumPathLength);
        builder.Property(settings => settings.Region).HasMaxLength(BackupSettings.MaximumRegionLength);
        builder.Property(settings => settings.LastMessage).HasMaxLength(BackupSettings.MaximumMessageLength);
    }
}
