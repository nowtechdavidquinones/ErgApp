using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Auditing;
using ErgApp.Server.Domain.Plans;

namespace ErgApp.Server.Application.Plans;

/// <summary>
/// A box's training plans: its coaches write them (every change in the audit log); its members see them, join one
/// from a Monday and leave it, and each day get the sessions of the plans they follow. Only a coach sees who follows a plan.
/// </summary>
public sealed class BoxPlans(IPlanStore plans, IAccountStore accounts, BoxAccess access, TimeProvider timeProvider)
{
    public const int MostPlansPerBox = 50;

    public async Task<Outcome<IReadOnlyList<PlanOverview>>> ListAsync(Caller caller, Guid boxId, CancellationToken cancellationToken)
    {
        Outcome<BoxCaller> member = await access.RequireAsync(caller, boxId, BoxPermissions.None, cancellationToken);
        if (!member.Succeeded)
        {
            return Outcome.Fail<IReadOnlyList<PlanOverview>>(member.Error!.Value);
        }

        DateOnly today = member.Value!.Box.DayAt(timeProvider.GetUtcNow());
        IReadOnlyList<TrainingPlan> found = await plans.OfBoxAsync(boxId, cancellationToken);
        ILookup<Guid, PlanEnrollment> enrollments = (await plans.EnrollmentsOfPlansAsync([.. found.Select(plan => plan.Id)], cancellationToken)).ToLookup(enrollment => enrollment.PlanId);
        return Outcome.Success<IReadOnlyList<PlanOverview>>([.. found.Select(plan =>
        {
            PlanEnrollment? mine = enrollments[plan.Id].FirstOrDefault(enrollment => enrollment.UserId == caller.UserId);
            return new PlanOverview(plan, enrollments[plan.Id].Count(), mine, mine is null ? null : plan.WeekOf(mine.StartMonday, today));
        })]);
    }

    public async Task<Outcome<PlanDetail>> GetAsync(Caller caller, Guid boxId, Guid planId, CancellationToken cancellationToken)
    {
        Outcome<BoxCaller> member = await access.RequireAsync(caller, boxId, BoxPermissions.None, cancellationToken);
        if (!member.Succeeded)
        {
            return Outcome.Fail<PlanDetail>(member.Error!.Value);
        }

        TrainingPlan? plan = await plans.FindAsync(planId, cancellationToken);
        if (plan?.BoxId != boxId)
        {
            return Outcome.Fail<PlanDetail>(AccountError.NotFound);
        }

        DateOnly today = member.Value!.Box.DayAt(timeProvider.GetUtcNow());
        IReadOnlyList<PlanEnrollment> enrollments = await plans.EnrollmentsOfPlansAsync([planId], cancellationToken);
        PlanEnrollment? mine = enrollments.FirstOrDefault(enrollment => enrollment.UserId == caller.UserId);
        IReadOnlyList<PlanAthlete>? roster = null;
        if (member.Value.Membership.Has(BoxPermissions.Coach))
        {
            Dictionary<Guid, string> names = (await accounts.MembersOfAsync(boxId, cancellationToken)).ToDictionary(other => other.User.Id, other => other.User.DisplayName);
            roster = [.. enrollments.Where(enrollment => names.ContainsKey(enrollment.UserId))
                .Select(enrollment => new PlanAthlete(enrollment.UserId, names[enrollment.UserId], enrollment.StartMonday, plan.WeekOf(enrollment.StartMonday, today)))
                .OrderBy(athlete => athlete.DisplayName, StringComparer.CurrentCulture)];
        }

        return Outcome.Success(new PlanDetail(plan, enrollments.Count, mine, mine is null ? null : plan.WeekOf(mine.StartMonday, today), roster));
    }

    public async Task<Outcome<TrainingPlan>> CreateAsync(Caller caller, Guid boxId, PlanInput input, CancellationToken cancellationToken)
    {
        Outcome<BoxCaller> coach = await access.RequireAsync(caller, boxId, BoxPermissions.Coach, cancellationToken);
        if (!coach.Succeeded)
        {
            return Outcome.Fail<TrainingPlan>(coach.Error!.Value);
        }

        IReadOnlyList<string> problems = TrainingPlan.Problems(input);
        if (problems.Count > 0)
        {
            return Outcome.Fail<TrainingPlan>(AccountError.InvalidPlan, problems);
        }

        if ((await plans.OfBoxAsync(boxId, cancellationToken)).Count >= MostPlansPerBox)
        {
            return Outcome.Fail<TrainingPlan>(AccountError.InvalidPlan, ["count"]);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        TrainingPlan plan = TrainingPlan.Create(boxId, input, caller.UserId, now);
        plans.Add(plan);
        accounts.Add(AuditEntry.Record(now, "plan_created", caller.UserId, boxId, caller.Client.IpAddress, caller.Client.Device, $"plan {plan.Id}"));
        await plans.SaveChangesAsync(cancellationToken);
        return Outcome.Success(plan);
    }

    /// <summary>Those who follow it keep their start; if it gets shorter, those past its end have finished it.</summary>
    public async Task<Outcome<TrainingPlan>> ChangeAsync(Caller caller, Guid boxId, Guid planId, PlanInput input, CancellationToken cancellationToken)
    {
        Outcome<TrainingPlan> found = await CoachsAsync(caller, boxId, planId, cancellationToken);
        if (!found.Succeeded)
        {
            return found;
        }

        IReadOnlyList<string> problems = TrainingPlan.Problems(input);
        if (problems.Count > 0)
        {
            return Outcome.Fail<TrainingPlan>(AccountError.InvalidPlan, problems);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        found.Value!.Change(input, now);
        accounts.Add(AuditEntry.Record(now, "plan_changed", caller.UserId, boxId, caller.Client.IpAddress, caller.Client.Device, $"plan {planId}"));
        await plans.SaveChangesAsync(cancellationToken);
        return found;
    }

    public async Task<Outcome<bool>> DeleteAsync(Caller caller, Guid boxId, Guid planId, CancellationToken cancellationToken)
    {
        Outcome<TrainingPlan> found = await CoachsAsync(caller, boxId, planId, cancellationToken);
        if (!found.Succeeded)
        {
            return Outcome.Fail<bool>(found.Error!.Value);
        }

        foreach (PlanEnrollment enrollment in await plans.EnrollmentsOfPlansAsync([planId], cancellationToken))
        {
            plans.Remove(enrollment);
        }

        plans.Remove(found.Value!);
        accounts.Add(AuditEntry.Record(timeProvider.GetUtcNow(), "plan_deleted", caller.UserId, boxId, caller.Client.IpAddress, caller.Client.Device, $"plan {planId}"));
        await plans.SaveChangesAsync(cancellationToken);
        return Outcome.Success(true);
    }

    /// <summary>
    /// Joins the caller to a plan of a box they are in from a Monday (up to 12 weeks back or ahead), or moves their start
    /// if they follow it already. To anyone outside the box the plan does not exist.
    /// </summary>
    public async Task<Outcome<TrainingPlan>> JoinAsync(Caller caller, Guid planId, DateOnly startMonday, CancellationToken cancellationToken)
    {
        TrainingPlan? plan = await plans.FindAsync(planId, cancellationToken);
        if (plan is null)
        {
            return Outcome.Fail<TrainingPlan>(AccountError.NotFound);
        }

        Outcome<BoxCaller> member = await access.RequireAsync(caller, plan.BoxId, BoxPermissions.None, cancellationToken);
        if (!member.Succeeded)
        {
            return Outcome.Fail<TrainingPlan>(member.Error!.Value);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        if (!PlanEnrollment.CanStartOn(startMonday, member.Value!.Box.DayAt(now)))
        {
            return Outcome.Fail<TrainingPlan>(AccountError.InvalidPlan, ["start"]);
        }

        PlanEnrollment? enrollment = await plans.FindEnrollmentAsync(planId, caller.UserId, cancellationToken);
        if (enrollment is null)
        {
            plans.Add(PlanEnrollment.Join(planId, caller.UserId, startMonday, now));
        }
        else
        {
            enrollment.StartOn(startMonday);
        }

        await plans.SaveChangesAsync(cancellationToken);
        return Outcome.Success(plan);
    }

    public async Task<Outcome<bool>> LeaveAsync(Caller caller, Guid planId, CancellationToken cancellationToken)
    {
        TrainingPlan? plan = await plans.FindAsync(planId, cancellationToken);
        if (plan is null)
        {
            return Outcome.Fail<bool>(AccountError.NotFound);
        }

        Outcome<BoxCaller> member = await access.RequireAsync(caller, plan.BoxId, BoxPermissions.None, cancellationToken);
        if (!member.Succeeded)
        {
            return Outcome.Fail<bool>(member.Error!.Value);
        }

        PlanEnrollment? enrollment = await plans.FindEnrollmentAsync(planId, caller.UserId, cancellationToken);
        if (enrollment is null)
        {
            return Outcome.Fail<bool>(AccountError.NotFound);
        }

        plans.Remove(enrollment);
        await plans.SaveChangesAsync(cancellationToken);
        return Outcome.Success(true);
    }

    /// <summary>The plans of this box the caller follows and still has ahead or under way, with today's sessions (none on a day off).</summary>
    public async Task<Outcome<IReadOnlyList<PlanToday>>> TodayAsync(Caller caller, Guid boxId, CancellationToken cancellationToken)
    {
        Outcome<BoxCaller> member = await access.RequireAsync(caller, boxId, BoxPermissions.None, cancellationToken);
        if (!member.Succeeded)
        {
            return Outcome.Fail<IReadOnlyList<PlanToday>>(member.Error!.Value);
        }

        DateOnly today = member.Value!.Box.DayAt(timeProvider.GetUtcNow());
        List<PlanToday> days = [];
        foreach (PlanEnrollment enrollment in await plans.EnrollmentsOfUserAsync(caller.UserId, cancellationToken))
        {
            TrainingPlan? plan = await plans.FindAsync(enrollment.PlanId, cancellationToken);
            if (plan?.BoxId != boxId || today.DayNumber >= enrollment.StartMonday.AddDays(plan.Weeks * 7).DayNumber)
            {
                continue;
            }

            days.Add(new PlanToday(plan, enrollment, today, plan.WeekOf(enrollment.StartMonday, today), plan.SessionsOn(enrollment.StartMonday, today)));
        }

        return Outcome.Success<IReadOnlyList<PlanToday>>([.. days.OrderBy(day => day.Week is null).ThenBy(day => day.Plan.Name, StringComparer.CurrentCulture)]);
    }

    private async Task<Outcome<TrainingPlan>> CoachsAsync(Caller caller, Guid boxId, Guid planId, CancellationToken cancellationToken)
    {
        Outcome<BoxCaller> coach = await access.RequireAsync(caller, boxId, BoxPermissions.Coach, cancellationToken);
        if (!coach.Succeeded)
        {
            return Outcome.Fail<TrainingPlan>(coach.Error!.Value);
        }

        TrainingPlan? plan = await plans.FindAsync(planId, cancellationToken);
        return plan?.BoxId == boxId ? Outcome.Success(plan) : Outcome.Fail<TrainingPlan>(AccountError.NotFound);
    }
}

/// <summary>A plan in the box's list: how many follow it and, if the caller does, their start and the week they are in.</summary>
public sealed record PlanOverview(TrainingPlan Plan, int Athletes, PlanEnrollment? Mine, int? MyWeek);

/// <summary>A whole plan; <see cref="Roster"/> only for coaches.</summary>
public sealed record PlanDetail(TrainingPlan Plan, int Athletes, PlanEnrollment? Mine, int? MyWeek, IReadOnlyList<PlanAthlete>? Roster);

public sealed record PlanAthlete(Guid UserId, string DisplayName, DateOnly StartMonday, int? Week);

/// <summary>A plan the caller follows on a day: the week they are in (none before it starts) and that day's sessions.</summary>
public sealed record PlanToday(TrainingPlan Plan, PlanEnrollment Enrollment, DateOnly Day, int? Week, IReadOnlyList<PlanSession> Sessions);
