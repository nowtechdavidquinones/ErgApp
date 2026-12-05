using System.Text.Json;

using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Plans;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ErgApp.Server.Infrastructure.Persistence.Configurations;

/// <summary>
/// A plan's sessions are kept as one JSON text with the plan: they are always read and written whole, and a change
/// replaces the list, so comparing references is enough to know it changed.
/// </summary>
internal sealed class TrainingPlanConfiguration : IEntityTypeConfiguration<TrainingPlan>
{
    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.General);

    public void Configure(EntityTypeBuilder<TrainingPlan> builder)
    {
        builder.ToTable("TrainingPlans");
        builder.HasKey(plan => plan.Id);
        builder.Property(plan => plan.Id).ValueGeneratedNever();
        builder.Property(plan => plan.Name).HasMaxLength(TrainingPlan.MaximumNameLength).IsRequired();
        builder.Property(plan => plan.Description).HasMaxLength(TrainingPlan.MaximumDescriptionLength);
        builder.Ignore(plan => plan.Sessions);
        builder.Property<List<PlanSession>>("_sessions")
            .HasColumnName("Sessions")
            .IsRequired()
            .HasConversion(
                sessions => JsonSerializer.Serialize(sessions, s_json),
                json => JsonSerializer.Deserialize<List<PlanSession>>(json, s_json) ?? new List<PlanSession>(),
                new ValueComparer<List<PlanSession>>((left, right) => ReferenceEquals(left, right), sessions => sessions.Count, sessions => sessions));
        builder.HasOne<Box>().WithMany().HasForeignKey(plan => plan.BoxId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(plan => plan.BoxId);
    }
}

/// <summary>Removing an account removes its enrollments in the same save (one cascade path on SQL Server).</summary>
internal sealed class PlanEnrollmentConfiguration : IEntityTypeConfiguration<PlanEnrollment>
{
    public void Configure(EntityTypeBuilder<PlanEnrollment> builder)
    {
        builder.ToTable("PlanEnrollments");
        builder.HasKey(enrollment => new { enrollment.PlanId, enrollment.UserId });
        builder.HasOne<TrainingPlan>().WithMany().HasForeignKey(enrollment => enrollment.PlanId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<UserAccount>().WithMany().HasForeignKey(enrollment => enrollment.UserId).OnDelete(DeleteBehavior.NoAction);
        builder.HasIndex(enrollment => enrollment.UserId);
    }
}
