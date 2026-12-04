using ErgApp.Contracts.V1.Contests;
using ErgApp.Contracts.V1.Wods;
using ErgApp.Server.Api.Security;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Contests;
using ErgApp.Server.Domain.Contests;
using ErgApp.Server.Domain.Results;
using ErgApp.Server.Domain.Wods;

using Http = Microsoft.AspNetCore.Http.Results;

namespace ErgApp.Server.Api.Endpoints;

/// <summary>
/// Contests between friends, outside any box. Only those in a contest see it (to anyone else it does not exist) and
/// only its creator changes or removes it. Joining takes the code its creator shared, with the limit of sign-in attempts.
/// </summary>
internal static class ContestEndpoints
{
    public static IEndpointRouteBuilder MapContestEndpoints(this IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder contests = endpoints.MapGroup("/v1/contests").WithTags("Contests");

        contests.MapGet("/", async (HttpContext context, FriendContests friendContests, CancellationToken cancellationToken) =>
        {
            Caller caller = context.Caller();
            Outcome<IReadOnlyList<Contest>> outcome = await friendContests.MineAsync(caller, cancellationToken);
            return outcome.Succeeded
                ? Http.Ok<IReadOnlyList<ContestResponse>>([.. outcome.Value!.Select(contest => ToResponse(contest, caller.UserId, Clock(context)))])
                : Problems.For(outcome.Error!.Value);
        });

        contests.MapGet("/{contestId:guid}", async (Guid contestId, HttpContext context, FriendContests friendContests, CancellationToken cancellationToken) =>
            Answer(await friendContests.GetAsync(context.Caller(), contestId, cancellationToken), context));

        contests.MapPost("/", async (ContestRequest request, HttpContext context, FriendContests friendContests, CancellationToken cancellationToken) =>
        {
            Outcome<Contest> outcome = await friendContests.CreateAsync(context.Caller(), ToPlan(request), request.OpensAt, request.ClosesAt, cancellationToken);
            return outcome.Succeeded
                ? Http.Created($"/v1/contests/{outcome.Value!.Id}", ToResponse(outcome.Value, context.Caller().UserId, Clock(context)))
                : Problems.For(outcome.Error!.Value, outcome.Details);
        });

        contests.MapPut("/{contestId:guid}", async (Guid contestId, ContestRequest request, HttpContext context, FriendContests friendContests, CancellationToken cancellationToken) =>
            Answer(await friendContests.ChangeAsync(context.Caller(), contestId, ToPlan(request), request.OpensAt, request.ClosesAt, cancellationToken), context));

        contests.MapDelete("/{contestId:guid}", async (Guid contestId, HttpContext context, FriendContests friendContests, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await friendContests.DeleteAsync(context.Caller(), contestId, cancellationToken)));

        contests.MapPost("/share", async (ShareWorkoutRequest request, HttpContext context, FriendContests friendContests, CancellationToken cancellationToken) =>
        {
            Outcome<Contest> outcome = await friendContests.ShareAsync(context.Caller(), ToPlan(request), cancellationToken);
            return outcome.Succeeded
                ? Http.Created($"/v1/contests/{outcome.Value!.Id}", ToResponse(outcome.Value, context.Caller().UserId, Clock(context)))
                : Problems.For(outcome.Error!.Value, outcome.Details);
        });

        contests.MapPost("/{contestId:guid}/link", async (Guid contestId, HttpContext context, FriendContests friendContests, CancellationToken cancellationToken) =>
            Answer(await friendContests.RenewInviteAsync(context.Caller(), contestId, cancellationToken), context));

        contests.MapPost("/join-shared", async (JoinSharedRequest request, HttpContext context, FriendContests friendContests, CancellationToken cancellationToken) =>
            Answer(await friendContests.JoinByInviteAsync(context.Caller(), request.Invite, cancellationToken), context))
            .RequireRateLimiting(AccountEndpoints.CredentialsLimit);

        contests.MapPost("/join", async (JoinContestRequest request, HttpContext context, FriendContests friendContests, CancellationToken cancellationToken) =>
            Answer(await friendContests.JoinAsync(context.Caller(), request.Code, cancellationToken), context))
            .RequireRateLimiting(AccountEndpoints.CredentialsLimit);

        contests.MapPost("/{contestId:guid}/leave", async (Guid contestId, HttpContext context, FriendContests friendContests, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await friendContests.LeaveAsync(context.Caller(), contestId, cancellationToken)));

        contests.MapGet("/{contestId:guid}/ranking", async (Guid contestId, HttpContext context, ContestRanking ranking, CancellationToken cancellationToken) =>
        {
            Caller caller = context.Caller();
            Outcome<ContestStanding> outcome = await ranking.ExecuteAsync(caller, contestId, cancellationToken);
            if (!outcome.Succeeded)
            {
                return Problems.For(outcome.Error!.Value);
            }

            ContestStanding standing = outcome.Value!;
            return Http.Ok(new ContestRankingResponse(
                ToResponse(standing.Contest, caller.UserId, Clock(context)),
                [.. standing.Rows.Select(row => ToRow(row, standing.LikesOf(row.Result.Id)))],
                standing.Mine is null ? null : ToRow(standing.Mine, standing.LikesOf(standing.Mine.Result.Id)),
                standing.Waiting));
        });

        return endpoints;
    }

    private static TimeProvider Clock(HttpContext context) => context.RequestServices.GetRequiredService<TimeProvider>();

    private static IResult Answer(Outcome<Contest> outcome, HttpContext context)
        => outcome.Succeeded ? Http.Ok(ToResponse(outcome.Value!, context.Caller().UserId, Clock(context))) : Problems.For(outcome.Error!.Value, outcome.Details);

    internal static WodInput ToPlan(ContestRequest request) => WodEndpoints.ToInput(new WodRequest(
        new DateOnly(2000, 1, 1),
        request.Title,
        request.Description,
        request.Scoring,
        request.TransitionsIncluded,
        request.TimeCapMs,
        request.Segments,
        Kind: WodKinds.Daily,
        Attempts: request.Attempts));

    internal static WodInput ToPlan(ShareWorkoutRequest request) => ToPlan(new ContestRequest(
        request.Title,
        request.Description,
        request.Scoring,
        request.TransitionsIncluded,
        request.TimeCapMs,
        request.Segments,
        DateTimeOffset.MinValue,
        DateTimeOffset.MinValue,
        WodAttemptRules.Best));

    /// <summary>The link goes only to the creator of a shared workout, and only while it lets people in.</summary>
    internal static ContestResponse ToResponse(Contest contest, Guid caller, TimeProvider? clock = null)
    {
        DateTimeOffset now = (clock ?? TimeProvider.System).GetUtcNow();
        string? invite = contest.IsOwnedBy(caller) ? contest.InviteAt(now) : null;
        return Respond(contest, caller) with
        {
            Code = contest.IsShared ? string.Empty : contest.Code,
            IsShared = contest.IsShared,
            Invite = invite,
            InviteExpiresAt = invite is null ? null : contest.InviteExpiresAt,
        };
    }

    private static ContestResponse Respond(Contest contest, Guid caller) => new(
        contest.Id,
        contest.Code,
        contest.Title,
        contest.Description,
        ResultMapping.From(contest.Scoring),
        contest.TransitionsIncluded,
        contest.TimeCap is TimeSpan cap ? ResultMapping.Milliseconds(cap) : null,
        [.. contest.Segments.OrderBy(segment => segment.Position).Select(segment => new WodSegmentDto(
            ResultMapping.From(segment.Machine),
            segment.Activity,
            ResultMapping.From(segment.TargetKind),
            segment.TargetValue,
            segment.RestAfter is TimeSpan rest ? ResultMapping.Milliseconds(rest) : null,
            segment.TargetStrokeRate,
            segment.Note,
            segment.Movement,
            segment.LoadKilograms,
            segment.StrokeRateCap,
            WodEndpoints.FromPaceKind(segment.PaceKind),
            segment.PaceMs,
            segment.PaceMarginMs,
            WodEndpoints.FromPowerKind(segment.PowerKind),
            segment.PowerValue,
            segment.PowerMarginPercent))],
        contest.OpensAt,
        contest.ClosesAt,
        contest.Attempts == WodAttempts.First ? WodAttemptRules.First : WodAttemptRules.Best,
        contest.IsOwnedBy(caller),
        contest.Members.Count,
        contest.IsGlobal,
        contest.HasMember(caller));

    private static ContestRankingRowResponse ToRow(ContestRankingRow row, LikeSummary likes) => new(
        row.Position,
        row.UserId,
        row.DisplayName,
        row.Result.Id,
        row.Result.IsFinished,
        ResultMapping.Milliseconds(row.Result.TotalTime),
        row.Result.CompletedSegments,
        row.Result.PartialWork,
        row.Result.TotalMeters,
        row.Result.TotalCalories,
        likes.Count,
        likes.Mine);
}
