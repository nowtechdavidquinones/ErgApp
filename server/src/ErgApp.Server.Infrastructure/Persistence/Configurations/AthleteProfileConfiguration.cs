using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Athletes;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ErgApp.Server.Infrastructure.Persistence.Configurations;

internal sealed class AthleteProfileConfiguration : IEntityTypeConfiguration<AthleteProfile>
{
    public void Configure(EntityTypeBuilder<AthleteProfile> builder)
    {
        builder.ToTable("AthleteProfiles");
        builder.HasKey(profile => profile.UserId);
        builder.Property(profile => profile.Nickname).HasMaxLength(AthleteProfile.MaximumNicknameLength);
        builder.HasOne<UserAccount>().WithOne().HasForeignKey<AthleteProfile>(profile => profile.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
