using ErgApp.Server.Domain.Accounts;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ErgApp.Server.Infrastructure.Persistence.Configurations;

internal sealed class BoxConfiguration : IEntityTypeConfiguration<Box>
{
    public void Configure(EntityTypeBuilder<Box> builder)
    {
        builder.ToTable("Boxes");
        builder.HasKey(box => box.Id);
        builder.Property(box => box.Id).ValueGeneratedNever();
        builder.Property(box => box.TimeZone).HasMaxLength(Box.MaximumTimeZoneLength).IsRequired().HasDefaultValue(Box.DefaultTimeZone);
        builder.Property(box => box.AgeLimits).HasMaxLength(Box.MaximumAgeLimitsLength);
        builder.Property(box => box.Name).HasMaxLength(Box.MaximumNameLength).IsRequired();
        builder.Property(box => box.JoinCode).HasMaxLength(Box.JoinCodeLength);
        builder.HasIndex(box => box.JoinCode).IsUnique();
    }
}
