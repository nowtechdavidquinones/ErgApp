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
    }
}
