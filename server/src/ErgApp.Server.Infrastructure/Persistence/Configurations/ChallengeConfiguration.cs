using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Challenges;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ErgApp.Server.Infrastructure.Persistence.Configurations;

internal sealed class ChallengeConfiguration : IEntityTypeConfiguration<Challenge>
{
    public void Configure(EntityTypeBuilder<Challenge> builder)
    {
        builder.ToTable("Challenges");
        builder.HasKey(challenge => challenge.Id);
        builder.Property(challenge => challenge.Id).ValueGeneratedNever();
        builder.Property(challenge => challenge.Name).HasMaxLength(Challenge.MaximumNameLength).IsRequired();
        builder.Property(challenge => challenge.Description).HasMaxLength(Challenge.MaximumDescriptionLength);
        builder.HasOne<Box>().WithMany().HasForeignKey(challenge => challenge.BoxId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(challenge => new { challenge.BoxId, challenge.FirstDay });
        builder.Ignore(challenge => challenge.IsGlobal);
        builder.HasMany(challenge => challenge.Members).WithOne().HasForeignKey(member => member.ChallengeId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(challenge => challenge.Members).HasField("_members").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

/// <summary>Removing an account removes its sign-ups in the same save (one cascade path on SQL Server).</summary>
internal sealed class ChallengeMemberConfiguration : IEntityTypeConfiguration<ChallengeMember>
{
    public void Configure(EntityTypeBuilder<ChallengeMember> builder)
    {
        builder.ToTable("ChallengeMembers");
        builder.HasKey(member => new { member.ChallengeId, member.UserId });
        builder.HasOne<UserAccount>().WithMany().HasForeignKey(member => member.UserId).OnDelete(DeleteBehavior.NoAction);
        builder.HasIndex(member => member.UserId);
    }
}
