using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Contests;
using ErgApp.Server.Domain.Results;
using ErgApp.Server.Domain.Wods;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ErgApp.Server.Infrastructure.Persistence.Configurations;

/// <summary>Durations are stored as ticks: every engine sorts them, and none has a 24-hour ceiling.</summary>
internal sealed class WorkoutResultConfiguration : IEntityTypeConfiguration<WorkoutResult>
{
    public void Configure(EntityTypeBuilder<WorkoutResult> builder)
    {
        builder.ToTable("Results");
        builder.HasKey(result => result.Id);
        builder.Property(result => result.Id).ValueGeneratedNever();
        builder.Property(result => result.Name).HasMaxLength(WorkoutResult.MaximumNameLength).IsRequired();
        builder.Property(result => result.ReviewNote).HasMaxLength(WorkoutResult.MaximumNoteLength);
        builder.Property(result => result.Suspicions).HasMaxLength(ResultIntegrity.MaximumLength);
        builder.Ignore(result => result.NeedsCoachLook);
        builder.Property(result => result.TotalTime).HasConversion<long>();
        builder.Property(result => result.ActiveTime).HasConversion<long>();
        builder.Ignore(result => result.CountsInBox);
        builder.HasMany(result => result.Segments).WithOne().HasForeignKey(segment => segment.ResultId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(result => result.Segments).HasField("_segments").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasMany(result => result.Traces).WithOne().HasForeignKey(trace => trace.ResultId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(result => result.Traces).HasField("_traces").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasOne<UserAccount>().WithMany().HasForeignKey(result => result.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Box>().WithMany().HasForeignKey(result => result.BoxId).OnDelete(DeleteBehavior.SetNull);

        // Removing a WOD unlinks its results in the same save (SQL Server allows only one cascade path from a box).
        builder.HasOne<Wod>().WithMany().HasForeignKey(result => result.WodId).OnDelete(DeleteBehavior.NoAction);
        builder.HasIndex(result => result.WodId);

        // Removing a contest or leaving it unlinks the results in the same save.
        builder.HasOne<Contest>().WithMany().HasForeignKey(result => result.ContestId).OnDelete(DeleteBehavior.NoAction);
        builder.HasIndex(result => result.ContestId);
        builder.HasIndex(result => new { result.UserId, result.StartedAt });
        builder.HasIndex(result => new { result.BoxId, result.StartedAt });
    }
}

internal sealed class ResultSegmentConfiguration : IEntityTypeConfiguration<ResultSegment>
{
    public void Configure(EntityTypeBuilder<ResultSegment> builder)
    {
        builder.ToTable("ResultSegments");
        builder.HasKey(segment => new { segment.ResultId, segment.Position });
        builder.Property(segment => segment.Activity).HasMaxLength(ResultSegment.MaximumActivityLength);
        builder.Property(segment => segment.Movement).HasMaxLength(Movements.MaximumCodeLength);
        builder.Property(segment => segment.Technique).HasMaxLength(ResultSegment.MaximumTechniqueLength);
        builder.Property(segment => segment.Elapsed).HasConversion<long>();
        builder.Ignore(segment => segment.FinishedAt);
    }
}

internal sealed class ResultTraceConfiguration : IEntityTypeConfiguration<ResultTrace>
{
    public void Configure(EntityTypeBuilder<ResultTrace> builder)
    {
        builder.ToTable("ResultTraces");
        builder.HasKey(trace => new { trace.ResultId, trace.Position });
        builder.Property(trace => trace.Data).HasMaxLength(ResultTrace.MaximumLength).IsRequired();
    }
}

internal sealed class ResultPhotoConfiguration : IEntityTypeConfiguration<ResultPhoto>
{
    public void Configure(EntityTypeBuilder<ResultPhoto> builder)
    {
        builder.ToTable("ResultPhotos");
        builder.HasKey(photo => photo.ResultId);
        builder.Property(photo => photo.ContentType).HasMaxLength(32).IsRequired();
        builder.Property(photo => photo.Content).HasMaxLength(ResultPhoto.LargestStoredBytes).IsRequired();
        builder.HasOne<WorkoutResult>().WithOne().HasForeignKey<ResultPhoto>(photo => photo.ResultId).OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>Removing a result takes its likes; removing an account takes the likes it gave (one cascade path on SQL Server).</summary>
internal sealed class ResultLikeConfiguration : IEntityTypeConfiguration<ResultLike>
{
    public void Configure(EntityTypeBuilder<ResultLike> builder)
    {
        builder.ToTable("ResultLikes");
        builder.HasKey(like => new { like.ResultId, like.UserId });
        builder.HasOne<WorkoutResult>().WithMany().HasForeignKey(like => like.ResultId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<UserAccount>().WithMany().HasForeignKey(like => like.UserId).OnDelete(DeleteBehavior.NoAction);
        builder.HasIndex(like => like.UserId);
    }
}
