using ErgApp.Contracts.V1.GlobalEvents;
using ErgApp.Contracts.V1.Platform;
using ErgApp.Server.Api.Security;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Challenges;
using ErgApp.Server.Application.PlatformEvents;
using ErgApp.Server.Application.Rankings;
using ErgApp.Server.Domain.Challenges;
using ErgApp.Server.Domain.Contests;

using Http = Microsoft.AspNetCore.Http.Results;

namespace ErgApp.Server.Api.Endpoints;

/// <summary>
/// The WODs and challenges for every box. Any athlete lists them and signs up; the rankings are for those who signed
/// up. The platform admins set them up under /v1/platform, which to anyone else does not exist.
/// </summary>
internal static class GlobalEndpoints
{
    public static IEndpointRouteBuilder MapGlobalEndpoints(this IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder global = endpoints.MapGroup("/v1/global").WithTags("Global");

        global.MapGet("/", async (HttpContext context, GlobalEvents events, CancellationToken cancellationToken) =>
        {
            Caller caller = context.Caller();
            Outcome<GlobalEventsView> outcome = await events.ListAsync(caller, cancellationToken);
            return outcome.Succeeded
                ? Http.Ok(new GlobalEventsResponse(
                    [.. outcome.Value!.Wods.Select(entry => ContestEndpoints.ToResponse(entry.Wod, caller.UserId))],
                    [.. outcome.Value.Challenges.Select(entry => ChallengeEndpoints.ToResponse(entry.Challenge, caller.UserId))]))
                : Problems.For(outcome.Error!.Value);
        });

        global.MapPost("/wods/{contestId:guid}/join", async (Guid contestId, HttpContext context, GlobalEvents events, CancellationToken cancellationToken) =>
            AnswerWod(await events.JoinWodAsync(context.Caller(), contestId, cancellationToken), context));

        global.MapPost("/challenges/{challengeId:guid}/join", async (Guid challengeId, HttpContext context, GlobalEvents events, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await events.JoinChallengeAsync(context.Caller(), challengeId, join: true, cancellationToken)));

        global.MapPost("/challenges/{challengeId:guid}/leave", async (Guid challengeId, HttpContext context, GlobalEvents events, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await events.JoinChallengeAsync(context.Caller(), challengeId, join: false, cancellationToken)));

        global.MapGet("/challenges/{challengeId:guid}/ranking", async (Guid challengeId, string? sex, string? age, string? weight, HttpContext context, GlobalEvents events, CancellationToken cancellationToken) =>
        {
            RankingFilter filter = new(AthleteMapping.ToSex(sex), AthleteMapping.ToAgeBand(age), AthleteMapping.ToWeightClass(weight));
            Outcome<ChallengeStanding> outcome = await events.StandingAsync(context.Caller(), challengeId, filter, cancellationToken);
            return outcome.Succeeded ? Http.Ok(ChallengeEndpoints.ToRanking(outcome.Value!, context.Caller().UserId)) : Problems.For(outcome.Error!.Value);
        });

        RouteGroupBuilder platform = endpoints.MapGroup("/v1/platform/global").WithTags("Platform");

        platform.MapPost("/wods", async (GlobalWodRequest? request, HttpContext context, GlobalEvents events, CancellationToken cancellationToken) =>
            await AdminFirstAsync(context, events, request?.Reason, request?.Wod, AccountError.InvalidContest, async wod =>
                AnswerWod(await events.CreateWodAsync(context.Caller(), ContestEndpoints.ToPlan(wod), wod.OpensAt, wod.ClosesAt, request!.Reason, cancellationToken), context), cancellationToken));

        platform.MapPut("/wods/{contestId:guid}", async (Guid contestId, GlobalWodRequest? request, HttpContext context, GlobalEvents events, CancellationToken cancellationToken) =>
            await AdminFirstAsync(context, events, request?.Reason, request?.Wod, AccountError.InvalidContest, async wod =>
                AnswerWod(await events.ChangeWodAsync(context.Caller(), contestId, ContestEndpoints.ToPlan(wod), wod.OpensAt, wod.ClosesAt, request!.Reason, cancellationToken), context), cancellationToken));

        platform.MapPost("/wods/{contestId:guid}/delete", async (Guid contestId, PlatformActionRequest request, HttpContext context, GlobalEvents events, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await events.DeleteWodAsync(context.Caller(), contestId, request.Reason, cancellationToken)));

        platform.MapPost("/challenges", async (GlobalChallengeRequest? request, HttpContext context, GlobalEvents events, CancellationToken cancellationToken) =>
            await AdminFirstAsync(context, events, request?.Reason, request?.Challenge, AccountError.InvalidChallenge, async challenge =>
                AnswerChallenge(await events.SaveChallengeAsync(context.Caller(), null, ChallengeEndpoints.ToInput(challenge), request!.Reason, cancellationToken), context), cancellationToken));

        platform.MapPut("/challenges/{challengeId:guid}", async (Guid challengeId, GlobalChallengeRequest? request, HttpContext context, GlobalEvents events, CancellationToken cancellationToken) =>
            await AdminFirstAsync(context, events, request?.Reason, request?.Challenge, AccountError.InvalidChallenge, async challenge =>
                AnswerChallenge(await events.SaveChallengeAsync(context.Caller(), challengeId, ChallengeEndpoints.ToInput(challenge), request!.Reason, cancellationToken), context), cancellationToken));

        platform.MapPost("/challenges/{challengeId:guid}/delete", async (Guid challengeId, PlatformActionRequest request, HttpContext context, GlobalEvents events, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await events.DeleteChallengeAsync(context.Caller(), challengeId, request.Reason, cancellationToken)));

        return endpoints;
    }

    /// <summary>The platform admin is checked before anything in the body is read: to anyone else the action does not exist.</summary>
    private static async Task<IResult> AdminFirstAsync<T>(HttpContext context, GlobalEvents events, string? reason, T? body, AccountError missing, Func<T, Task<IResult>> act, CancellationToken cancellationToken)
        where T : class
    {
        Outcome<string> admin = await events.AdminAsync(context.Caller(), reason, cancellationToken);
        if (!admin.Succeeded)
        {
            return Problems.For(admin.Error!.Value);
        }

        return body is null ? Problems.For(missing) : await act(body);
    }

    private static IResult AnswerWod(Outcome<Contest> outcome, HttpContext context)
        => outcome.Succeeded ? Http.Ok(ContestEndpoints.ToResponse(outcome.Value!, context.Caller().UserId)) : Problems.For(outcome.Error!.Value, outcome.Details);

    private static IResult AnswerChallenge(Outcome<Challenge> outcome, HttpContext context)
        => outcome.Succeeded ? Http.Ok(ChallengeEndpoints.ToResponse(outcome.Value!, context.Caller().UserId)) : Problems.For(outcome.Error!.Value, outcome.Details);
}
