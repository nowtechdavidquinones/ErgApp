using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Cloud;

/// <summary>
/// A session of a box's training plan: its week (1 on), its day (1 Monday … 7 Sunday), title and notes, and the
/// workout to do (none if this app cannot program it).
/// </summary>
public sealed record CloudPlanSession(int Week, int Day, string Title, string? Notes, WorkoutPlan? Workout);

/// <summary>A plan in the box's list; <see cref="MyStart"/> and <see cref="MyWeek"/> only if the athlete follows it (no week before it starts or after it ends).</summary>
public sealed record CloudTrainingPlanSummary(Guid Id, Guid BoxId, string Name, string? Description, int Weeks, int Sessions, int Athletes, DateOnly? MyStart, int? MyWeek);

public sealed record CloudTrainingPlan(Guid Id, Guid BoxId, string Name, string? Description, int Weeks, IReadOnlyList<CloudPlanSession> Sessions, int Athletes, DateOnly? MyStart, int? MyWeek);

/// <summary>A plan the athlete follows, today: the week they are in (none before it starts) and today's sessions (none on a day off).</summary>
public sealed record CloudPlanToday(Guid PlanId, string PlanName, int Weeks, DateOnly StartMonday, DateOnly Day, int? Week, int DayOfWeek, IReadOnlyList<CloudPlanSession> Sessions);

public interface ICloudTrainingPlans
{
    Task<IReadOnlyList<CloudTrainingPlanSummary>> TrainingPlansAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken);

    Task<CloudTrainingPlan> TrainingPlanAsync(Uri server, string accessToken, Guid boxId, Guid planId, CancellationToken cancellationToken);

    Task<IReadOnlyList<CloudPlanToday>> PlansTodayAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken);

    /// <summary>Joins a plan from a Monday, or moves the start of one already followed.</summary>
    Task<CloudTrainingPlan> JoinPlanAsync(Uri server, string accessToken, Guid planId, DateOnly startMonday, CancellationToken cancellationToken);

    Task LeavePlanAsync(Uri server, string accessToken, Guid planId, CancellationToken cancellationToken);
}

/// <summary>
/// The training plans of the athlete's box: the list to join one from a Monday, and today's sessions of those they
/// follow for the home screen. They need the server; without network the home screen simply shows none.
/// </summary>
public sealed class TrainingPlans(CloudConnection cloud, ICloudTrainingPlans api)
{
    /// <summary>The Monday of the week a day is in.</summary>
    public static DateOnly MondayOf(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    /// <summary>Today's sessions of the plans followed in the active box; none without a box, an account or network.</summary>
    public async Task<IReadOnlyList<CloudPlanToday>> TodayAsync(CancellationToken cancellationToken)
    {
        if (await ActiveBoxAsync(cancellationToken) is not Guid boxId)
        {
            return [];
        }

        CloudReply<IReadOnlyList<CloudPlanToday>> reply = await CloudReplies.RunAsync(
            cloud, (server, token, call) => api.PlansTodayAsync(server, token, boxId, call), cancellationToken);
        return reply.Value ?? [];
    }

    /// <summary>The box the athlete is seeing, if signed in and in one.</summary>
    public async Task<Guid?> ActiveBoxAsync(CancellationToken cancellationToken)
        => (await cloud.ReadySessionAsync(cancellationToken))?.ActiveBox?.BoxId;

    public Task<CloudReply<IReadOnlyList<CloudTrainingPlanSummary>>> ListAsync(Guid boxId, CancellationToken cancellationToken)
        => CloudReplies.RunAsync(cloud, (server, token, call) => api.TrainingPlansAsync(server, token, boxId, call), cancellationToken);

    public Task<CloudReply<CloudTrainingPlan>> GetAsync(Guid boxId, Guid planId, CancellationToken cancellationToken)
        => CloudReplies.RunAsync(cloud, (server, token, call) => api.TrainingPlanAsync(server, token, boxId, planId, call), cancellationToken);

    public Task<CloudReply<CloudTrainingPlan>> JoinAsync(Guid planId, DateOnly startMonday, CancellationToken cancellationToken)
        => CloudReplies.RunAsync(cloud, (server, token, call) => api.JoinPlanAsync(server, token, planId, startMonday, call), cancellationToken);

    public Task<CloudReply<bool>> LeaveAsync(Guid planId, CancellationToken cancellationToken)
        => CloudReplies.RunAsync(cloud, (server, token, call) => api.LeavePlanAsync(server, token, planId, call), cancellationToken);
}
