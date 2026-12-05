using ErgApp.Server.Domain.Plans;

namespace ErgApp.Server.Application.Abstractions;

public interface IPlanStore
{
    Task<TrainingPlan?> FindAsync(Guid planId, CancellationToken cancellationToken);

    /// <summary>A box's plans, by name.</summary>
    Task<IReadOnlyList<TrainingPlan>> OfBoxAsync(Guid boxId, CancellationToken cancellationToken);

    Task<IReadOnlyList<PlanEnrollment>> EnrollmentsOfPlansAsync(IReadOnlyCollection<Guid> planIds, CancellationToken cancellationToken);

    Task<IReadOnlyList<PlanEnrollment>> EnrollmentsOfUserAsync(Guid userId, CancellationToken cancellationToken);

    Task<PlanEnrollment?> FindEnrollmentAsync(Guid planId, Guid userId, CancellationToken cancellationToken);

    void Add(TrainingPlan plan);

    void Remove(TrainingPlan plan);

    void Add(PlanEnrollment enrollment);

    void Remove(PlanEnrollment enrollment);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
