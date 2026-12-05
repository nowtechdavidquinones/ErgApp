using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Domain.Plans;

using Microsoft.EntityFrameworkCore;

namespace ErgApp.Server.Infrastructure.Persistence;

internal sealed class EfPlanStore(ErgAppDbContext database) : IPlanStore
{
    public Task<TrainingPlan?> FindAsync(Guid planId, CancellationToken cancellationToken)
        => database.Set<TrainingPlan>().FirstOrDefaultAsync(plan => plan.Id == planId, cancellationToken);

    public async Task<IReadOnlyList<TrainingPlan>> OfBoxAsync(Guid boxId, CancellationToken cancellationToken)
        => await database.Set<TrainingPlan>().AsNoTracking().Where(plan => plan.BoxId == boxId).OrderBy(plan => plan.Name).Take(200).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<PlanEnrollment>> EnrollmentsOfPlansAsync(IReadOnlyCollection<Guid> planIds, CancellationToken cancellationToken)
        => planIds.Count == 0 ? [] : await database.Set<PlanEnrollment>().Where(enrollment => planIds.Contains(enrollment.PlanId)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<PlanEnrollment>> EnrollmentsOfUserAsync(Guid userId, CancellationToken cancellationToken)
        => await database.Set<PlanEnrollment>().AsNoTracking().Where(enrollment => enrollment.UserId == userId).Take(100).ToListAsync(cancellationToken);

    public Task<PlanEnrollment?> FindEnrollmentAsync(Guid planId, Guid userId, CancellationToken cancellationToken)
        => database.Set<PlanEnrollment>().FirstOrDefaultAsync(enrollment => enrollment.PlanId == planId && enrollment.UserId == userId, cancellationToken);

    public void Add(TrainingPlan plan) => database.Add(plan);

    public void Remove(TrainingPlan plan) => database.Remove(plan);

    public void Add(PlanEnrollment enrollment) => database.Add(enrollment);

    public void Remove(PlanEnrollment enrollment) => database.Remove(enrollment);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => database.SaveChangesAsync(cancellationToken);
}
