using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Contests;
using ErgApp.Server.Domain.Wods;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ErgApp.Server.Infrastructure.Persistence.Configurations;

internal sealed class ContestConfiguration : IEntityTypeConfiguration<Contest>
{
    public void Configure(EntityTypeBuilder<Contest> builder)
    {
        builder.ToTable("Contests");
        builder.HasKey(contest => contest.Id);
        builder.Property(contest => contest.Id).ValueGeneratedNever();
        builder.Property(contest => contest.Code).HasMaxLength(Contest.CodeLength).IsRequired();
        builder.Property(contest => contest.Title).HasMaxLength(Wod.MaximumTitleLength).IsRequired();
        builder.Property(contest => contest.Description).HasMaxLength(Wod.MaximumDescriptionLength);
        builder.Property(contest => contest.TimeCap).HasConversion<long?>();
        builder.Ignore(contest => contest.IsFull);
        builder.HasMany(contest => contest.Segments).WithOne().HasForeignKey(segment => segment.ContestId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(contest => contest.Segments).HasField("_segments").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasMany(contest => contest.Members).WithOne().HasForeignKey(member => member.ContestId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(contest => contest.Members).HasField("_members").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasOne<UserAccount>().WithMany().HasForeignKey(contest => contest.OwnerId).OnDelete(DeleteBehavior.Cascade);
        builder.Property(contest => contest.Invite).HasMaxLength(Contest.InviteLength);
        builder.HasIndex(contest => contest.Code).IsUnique();
        builder.HasIndex(contest => contest.Invite).IsUnique();
        builder.HasIndex(contest => contest.OwnerId);
    }
}

internal sealed class ContestSegmentConfiguration : IEntityTypeConfiguration<ContestSegment>
{
    public void Configure(EntityTypeBuilder<ContestSegment> builder)
    {
        builder.ToTable("ContestSegments");
        builder.HasKey(segment => new { segment.ContestId, segment.Position });
        builder.Property(segment => segment.Activity).HasMaxLength(Domain.Results.ResultSegment.MaximumActivityLength);
        builder.Property(segment => segment.Movement).HasMaxLength(Domain.Results.Movements.MaximumCodeLength);
        builder.Property(segment => segment.Note).HasMaxLength(WodSegment.MaximumNoteLength);
        builder.Property(segment => segment.RestAfter).HasConversion<long?>();
    }
}

/// <summary>Someone in a contest; removing their account takes them out (SQL Server: one cascade path, from the user).</summary>
internal sealed class ContestMemberConfiguration : IEntityTypeConfiguration<ContestMember>
{
    public void Configure(EntityTypeBuilder<ContestMember> builder)
    {
        builder.ToTable("ContestMembers");
        builder.HasKey(member => new { member.ContestId, member.UserId });
        builder.HasOne<UserAccount>().WithMany().HasForeignKey(member => member.UserId).OnDelete(DeleteBehavior.NoAction);
        builder.HasIndex(member => member.UserId);
    }
}
