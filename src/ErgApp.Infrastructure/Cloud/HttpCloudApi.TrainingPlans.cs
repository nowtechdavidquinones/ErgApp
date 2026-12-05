using ErgApp.Application.Cloud;
using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Plans;

namespace ErgApp.Infrastructure.Cloud;

/// <summary>The box's training plans, and following one.</summary>
public sealed partial class HttpCloudApi : ICloudTrainingPlans
{
    public Task<IReadOnlyList<CloudTrainingPlanSummary>> TrainingPlansAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken)
        => SendAsync<object, IReadOnlyList<PlanSummaryResponse>, IReadOnlyList<CloudTrainingPlanSummary>>(
            server, HttpMethod.Get, $"v1/boxes/{boxId}/plans", accessToken, null, null,
            ContractsJsonContext.Default.IReadOnlyListPlanSummaryResponse, list => [.. list.Select(ToSummary)], cancellationToken);

    public Task<CloudTrainingPlan> TrainingPlanAsync(Uri server, string accessToken, Guid boxId, Guid planId, CancellationToken cancellationToken)
        => SendAsync<object, PlanResponse, CloudTrainingPlan>(
            server, HttpMethod.Get, $"v1/boxes/{boxId}/plans/{planId}", accessToken, null, null,
            ContractsJsonContext.Default.PlanResponse, ToPlan, cancellationToken);

    public Task<IReadOnlyList<CloudPlanToday>> PlansTodayAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken)
        => SendAsync<object, IReadOnlyList<PlanTodayResponse>, IReadOnlyList<CloudPlanToday>>(
            server, HttpMethod.Get, $"v1/boxes/{boxId}/plans/today", accessToken, null, null,
            ContractsJsonContext.Default.IReadOnlyListPlanTodayResponse, list => [.. list.Select(ToToday)], cancellationToken);

    public Task<CloudTrainingPlan> JoinPlanAsync(Uri server, string accessToken, Guid planId, DateOnly startMonday, CancellationToken cancellationToken)
        => SendAsync(
            server, HttpMethod.Put, $"v1/me/plans/{planId}", accessToken,
            new PlanEnrollmentRequest(startMonday), ContractsJsonContext.Default.PlanEnrollmentRequest,
            ContractsJsonContext.Default.PlanResponse, ToPlan, cancellationToken);

    public Task LeavePlanAsync(Uri server, string accessToken, Guid planId, CancellationToken cancellationToken)
        => SendBodyAsync(server, HttpMethod.Delete, $"v1/me/plans/{planId}", accessToken, null, cancellationToken);

    private static CloudPlanSession ToSession(PlanSessionDto session)
        => new(session.Week, session.Day, session.Title, session.Notes, WodPlanMapping.PlanOf(session));

    private static CloudTrainingPlanSummary ToSummary(PlanSummaryResponse plan)
        => new(plan.Id, plan.BoxId, plan.Name, plan.Description, plan.Weeks, plan.Sessions, plan.Athletes, plan.MyStart, plan.MyWeek);

    private static CloudTrainingPlan ToPlan(PlanResponse plan)
        => new(plan.Id, plan.BoxId, plan.Name, plan.Description, plan.Weeks, [.. plan.Sessions.Select(ToSession)], plan.Athletes, plan.MyStart, plan.MyWeek);

    private static CloudPlanToday ToToday(PlanTodayResponse today)
        => new(today.PlanId, today.PlanName, today.Weeks, today.StartMonday, today.Day, today.Week, today.DayOfWeek, [.. today.Sessions.Select(ToSession)]);
}
