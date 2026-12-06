using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Concept2;
using ErgApp.Server.Domain.Results;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ErgApp.Server.Infrastructure.Persistence.Configurations;

/// <summary>Removing an account removes its link and requests in the same save (one cascade path on SQL Server).</summary>
internal sealed class Concept2LinkConfiguration : IEntityTypeConfiguration<Concept2Link>
{
    public void Configure(EntityTypeBuilder<Concept2Link> builder)
    {
        builder.ToTable("Concept2Links");
        builder.HasKey(link => link.UserId);
        builder.Property(link => link.ProtectedAccessToken).HasMaxLength(Concept2Link.MaximumTokenLength).IsRequired();
        builder.Property(link => link.ProtectedRefreshToken).HasMaxLength(Concept2Link.MaximumTokenLength).IsRequired();
        builder.Property(link => link.Username).HasMaxLength(Concept2Link.MaximumNameLength);
        builder.Property(link => link.TimeZone).HasMaxLength(64).IsRequired();
        builder.Property(link => link.LastError).HasMaxLength(Concept2Link.MaximumErrorLength);
        builder.HasOne<UserAccount>().WithMany().HasForeignKey(link => link.UserId).OnDelete(DeleteBehavior.NoAction);
    }
}

internal sealed class Concept2LinkRequestConfiguration : IEntityTypeConfiguration<Concept2LinkRequest>
{
    public void Configure(EntityTypeBuilder<Concept2LinkRequest> builder)
    {
        builder.ToTable("Concept2LinkRequests");
        builder.HasKey(request => request.StateHash);
        builder.Property(request => request.StateHash).HasMaxLength(64);
        builder.Property(request => request.TimeZone).HasMaxLength(64).IsRequired();
        builder.HasOne<UserAccount>().WithMany().HasForeignKey(request => request.UserId).OnDelete(DeleteBehavior.NoAction);
        builder.HasIndex(request => request.UserId);
    }
}

/// <summary>An upload goes with its result: a result taken away takes its upload with it (what is in the Logbook stays there).</summary>
internal sealed class Concept2UploadConfiguration : IEntityTypeConfiguration<Concept2Upload>
{
    public void Configure(EntityTypeBuilder<Concept2Upload> builder)
    {
        builder.ToTable("Concept2Uploads");
        builder.HasKey(upload => upload.ResultId);
        builder.Property(upload => upload.Error).HasMaxLength(Concept2Link.MaximumErrorLength);
        builder.Ignore(upload => upload.IsDone);
        builder.HasOne<WorkoutResult>().WithMany().HasForeignKey(upload => upload.ResultId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(upload => new { upload.State, upload.NextAttemptAt });
        builder.HasIndex(upload => upload.UserId);
    }
}
