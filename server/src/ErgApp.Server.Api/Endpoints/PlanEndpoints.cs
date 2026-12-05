using ErgApp.Contracts.V1.Plans;
using ErgApp.Server.Api.Security;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Plans;
using ErgApp.Server.Domain.Plans;
using ErgApp.Server.Domain.Wods;

using Http = Microsoft.AspNetCore.Http.Results;

namespace ErgApp.Server.Api.Endpoints;

/// <summary>
/// A box's training plans. Members see them and get today's sessions, and join one from a Monday or leave it (under
/// <c>/v1/me/plans</c>); coaches write, change and remove them and see who follows each.
/// </summary>
internal static class PlanEndpoints
{
    public static IEndpointRouteBuilder MapPlanEndpoints(this IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder plans = endpoints.MapGroup("/v1/boxes/{boxId:guid}/plans").WithTags("Plans");

        plans.MapGet("/", async (Guid boxId, HttpContext context, BoxPlans box, CancellationToken cancellationToken) =>
        {
            Outcome<IReadOnlyList<PlanOverview>> outcome = await box.ListAsync(context.Caller(), boxId, cancellationToken);
            return outcome.Succeeded
                ? Http.Ok<IReadOnlyList<PlanSummaryResponse>>([.. outcome.Value!.Select(ToSummary)])
                : Problems.For(outcome.Error!.Value);
        });

        plans.MapGet("/today", async (Guid boxId, HttpContext context, BoxPlans box, CancellationToken cancellationToken) =>
        {
            Outcome<IReadOnlyList<PlanToday>> outcome = await box.TodayAsync(context.Caller(), boxId, cancellationToken);
            return outcome.Succeeded
                ? Http.Ok<IReadOnlyList<PlanTodayResponse>>([.. outcome.Value!.Select(ToToday)])
                : Problems.For(outcome.Error!.Value);
        });

        plans.MapGet("/{planId:guid}", async (Guid boxId, Guid planId, HttpContext context, BoxPlans box, CancellationToken cancellationToken) =>
        {
            Outcome<PlanDetail> outcome = await box.GetAsync(context.Caller(), boxId, planId, cancellationToken);
            return outcome.Succeeded ? Http.Ok(ToResponse(outcome.Value!)) : Problems.For(outcome.Error!.Value);
        });

        plans.MapPost("/", async (Guid boxId, PlanRequest request, HttpContext context, BoxPlans box, CancellationToken cancellationToken) =>
        {
            Outcome<TrainingPlan> outcome = await box.CreateAsync(context.Caller(), boxId, ToInput(request), cancellationToken);
            return outcome.Succeeded
                ? Http.Created($"/v1/boxes/{boxId}/plans/{outcome.Value!.Id}", ToResponse(new PlanDetail(outcome.Value, 0, null, null, [])))
                : Problems.For(outcome.Error!.Value, outcome.Details);
        });

        plans.MapPut("/{planId:guid}", async (Guid boxId, Guid planId, PlanRequest request, HttpContext context, BoxPlans box, CancellationToken cancellationToken) =>
        {
            Outcome<TrainingPlan> outcome = await box.ChangeAsync(context.Caller(), boxId, planId, ToInput(request), cancellationToken);
            if (!outcome.Succeeded)
            {
                return Problems.For(outcome.Error!.Value, outcome.Details);
            }

            Outcome<PlanDetail> detail = await box.GetAsync(context.Caller(), boxId, planId, cancellationToken);
            return detail.Succeeded ? Http.Ok(ToResponse(detail.Value!)) : Problems.For(detail.Error!.Value);
        });

        plans.MapDelete("/{planId:guid}", async (Guid boxId, Guid planId, HttpContext context, BoxPlans box, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await box.DeleteAsync(context.Caller(), boxId, planId, cancellationToken)));

        // Following a plan is the athlete's own business: it changes nothing in the box.
        RouteGroupBuilder mine = endpoints.MapGroup("/v1/me/plans").WithTags("Plans");

        mine.MapPut("/{planId:guid}", async (Guid planId, PlanEnrollmentRequest request, HttpContext context, BoxPlans box, CancellationToken cancellationToken) =>
        {
            Outcome<TrainingPlan> outcome = await box.JoinAsync(context.Caller(), planId, request.StartMonday, cancellationToken);
            if (!outcome.Succeeded)
            {
                return Problems.For(outcome.Error!.Value, outcome.Details);
            }

            Outcome<PlanDetail> detail = await box.GetAsync(context.Caller(), outcome.Value!.BoxId, planId, cancellationToken);
            return detail.Succeeded ? Http.Ok(ToResponse(detail.Value!)) : Problems.For(detail.Error!.Value);
        });

        mine.MapDelete("/{planId:guid}", async (Guid planId, HttpContext context, BoxPlans box, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await box.LeaveAsync(context.Caller(), planId, cancellationToken)));

        return endpoints;
    }

    private static PlanInput ToInput(PlanRequest request) => new(
        request.Name ?? string.Empty,
        request.Description,
        request.Weeks,
        [.. (request.Sessions ?? []).Select(session => new PlanSession(
            session.Week,
            session.Day,
            new WodInput(
                session.Title,
                session.Notes,
                ResultMapping.ToScoring(session.Scoring),
                session.TransitionsIncluded,
                session.TimeCapMs is int cap ? TimeSpan.FromMilliseconds(cap) : null,
                [.. (session.Segments ?? []).Select(WodEndpoints.ToSegment)],
                WodKind.Extra)))]);

    internal static PlanSessionDto ToDto(PlanSession session) => new(
        session.Week,
        session.Day,
        session.Workout.Title ?? string.Empty,
        session.Workout.Description,
        ResultMapping.From(session.Workout.Scoring),
        session.Workout.TransitionsIncluded,
        session.Workout.TimeCap is TimeSpan cap ? ResultMapping.Milliseconds(cap) : null,
        [.. session.Workout.Segments.Select(WodEndpoints.ToDto)]);

    private static PlanSummaryResponse ToSummary(PlanOverview overview) => new(
        overview.Plan.Id,
        overview.Plan.BoxId,
        overview.Plan.Name,
        overview.Plan.Description,
        overview.Plan.Weeks,
        overview.Plan.Sessions.Count,
        overview.Athletes,
        overview.Mine?.StartMonday,
        overview.MyWeek,
        overview.Plan.UpdatedAt);

    private static PlanResponse ToResponse(PlanDetail detail) => new(
        detail.Plan.Id,
        detail.Plan.BoxId,
        detail.Plan.Name,
        detail.Plan.Description,
        detail.Plan.Weeks,
        [.. detail.Plan.Sessions.Select(ToDto)],
        detail.Athletes,
        detail.Mine?.StartMonday,
        detail.MyWeek,
        detail.Plan.UpdatedAt,
        detail.Roster?.Select(athlete => new PlanAthleteResponse(athlete.UserId, athlete.DisplayName, athlete.StartMonday, athlete.Week)).ToList());

    private static PlanTodayResponse ToToday(PlanToday today) => new(
        today.Plan.Id,
        today.Plan.Name,
        today.Plan.Weeks,
        today.Enrollment.StartMonday,
        today.Day,
        today.Week,
        TrainingPlan.DayNumberOf(today.Day),
        [.. today.Sessions.Select(ToDto)]);
}
