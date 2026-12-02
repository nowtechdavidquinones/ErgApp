using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Wods;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ErgApp.Server.Infrastructure.Persistence.Configurations;

internal sealed class WodConfiguration : IEntityTypeConfiguration<Wod>
{
    public void Configure(EntityTypeBuilder<Wod> builder)
    {
        builder.ToTable("Wods");
        builder.HasKey(wod => wod.Id);
        builder.Property(wod => wod.Id).ValueGeneratedNever();
        builder.Property(wod => wod.Title).HasMaxLength(Wod.MaximumTitleLength).IsRequired();
        builder.Property(wod => wod.Description).HasMaxLength(Wod.MaximumDescriptionLength);
        builder.Property(wod => wod.TimeCap).HasConversion<long?>();
        builder.HasMany(wod => wod.Segments).WithOne().HasForeignKey(segment => segment.WodId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(wod => wod.Segments).HasField("_segments").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasOne<Box>().WithMany().HasForeignKey(wod => wod.BoxId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(wod => new { wod.BoxId, wod.Day });
    }
}

internal sealed class WodSegmentConfiguration : IEntityTypeConfiguration<WodSegment>
{
    public void Configure(EntityTypeBuilder<WodSegment> builder)
    {
        builder.ToTable("WodSegments");
        builder.HasKey(segment => new { segment.WodId, segment.Position });
        builder.Property(segment => segment.Activity).HasMaxLength(Domain.Results.ResultSegment.MaximumActivityLength);
        builder.Property(segment => segment.Movement).HasMaxLength(Domain.Results.Movements.MaximumCodeLength);
        builder.Property(segment => segment.Note).HasMaxLength(WodSegment.MaximumNoteLength);
        builder.Property(segment => segment.RestAfter).HasConversion<long?>();
    }
}
