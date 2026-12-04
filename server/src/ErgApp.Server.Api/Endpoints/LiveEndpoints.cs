using ErgApp.Contracts.V1.Live;
using ErgApp.Server.Api.Security;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Live;
using ErgApp.Server.Domain.Athletes;
using ErgApp.Server.Domain.Results;

using Http = Microsoft.AspNetCore.Http.Results;

namespace ErgApp.Server.Api.Endpoints;

/// <summary>
/// The box's live sessions: coaches and managers run them under the box, athletes take part under <c>/v1/live</c>
/// (only as themselves, only in their own box), and the box's screen watches one with the token it got when a coach
/// typed its code. Nothing live is stored.
/// </summary>
internal static class LiveEndpoints
{
    /// <summary>A new screen code, per address: a screen asks for one every few minutes.</summary>
    public const string ScreenStartLimit = "screen-start";

    /// <summary>Typing a screen's code, per user: few tries, so nobody can guess another box's screen.</summary>
    public const string ScreenPairLimit = "screen-pair";

    /// <summary>The header with the screen's token: never in the address, which proxies write down.</summary>
    public const string ScreenTokenHeader = "X-Screen-Token";

    /// <summary>Lanes by heats when the coach does not say.</summary>
    public const int DefaultLanes = 8;

    public static IEndpointRouteBuilder MapLiveEndpoints(this IEndpointRouteBuilder endpoints)
    {
        MapControl(endpoints.MapGroup("/v1/boxes/{boxId:guid}/live").WithTags("Live"));
        MapAthletes(endpoints.MapGroup("/v1/live/{sessionId:guid}").WithTags("Live"));
        MapScreen(endpoints);
        return endpoints;
    }

    private static void MapControl(RouteGroupBuilder live)
    {
        live.MapGet("/", async (Guid boxId, HttpContext context, LiveControl control, CancellationToken cancellationToken) =>
        {
            Outcome<IReadOnlyList<LiveSummary>> outcome = await control.ListAsync(context.Caller(), boxId, cancellationToken);
            return outcome.Succeeded
                ? Http.Ok<IReadOnlyList<LiveSummaryResponse>>([.. outcome.Value!.Select(summary => new LiveSummaryResponse(
                    summary.Id, summary.WodId, summary.WodTitle, From(summary.Mode), From(summary.Phase), summary.Participants, summary.Joined, summary.OpenedAt))])
                : Problems.For(outcome.Error!.Value);
        });

        live.MapPost("/", async (Guid boxId, OpenLiveRequest request, HttpContext context, LiveControl control, CancellationToken cancellationToken) =>
        {
            LiveMode mode = ToMode(request.Mode);
            return Snapshot(await control.OpenAsync(context.Caller(), boxId, request.WodId, mode, request.Lanes ?? DefaultLanes, cancellationToken));
        });

        live.MapPost("/quick", async (Guid boxId, QuickLiveRequest request, HttpContext context, LiveControl control, CancellationToken cancellationToken) =>
        {
            LiveMode mode = ToMode(request.Mode);
            return Snapshot(await control.QuickAsync(
                context.Caller(),
                boxId,
                request.Wod is null ? null : WodEndpoints.ToInput(request.Wod),
                mode,
                request.Lanes ?? DefaultLanes,
                cancellationToken));
        });

        live.MapGet("/{sessionId:guid}", async (Guid boxId, Guid sessionId, HttpContext context, LiveControl control, CancellationToken cancellationToken) =>
            Snapshot(await control.SnapshotAsync(context.Caller(), boxId, sessionId, cancellationToken)));

        live.MapPost("/{sessionId:guid}/prepare", async (Guid boxId, Guid sessionId, HttpContext context, LiveControl control, CancellationToken cancellationToken) =>
            Snapshot(await control.PrepareAsync(context.Caller(), boxId, sessionId, cancellationToken)));

        live.MapPost("/{sessionId:guid}/start", async (Guid boxId, Guid sessionId, HttpContext context, LiveControl control, CancellationToken cancellationToken) =>
            Snapshot(await control.StartAsync(context.Caller(), boxId, sessionId, cancellationToken)));

        live.MapPost("/{sessionId:guid}/finish", async (Guid boxId, Guid sessionId, HttpContext context, LiveControl control, CancellationToken cancellationToken) =>
            Snapshot(await control.FinishHeatAsync(context.Caller(), boxId, sessionId, cancellationToken)));

        live.MapPost("/{sessionId:guid}/next", async (Guid boxId, Guid sessionId, HttpContext context, LiveControl control, CancellationToken cancellationToken) =>
            Snapshot(await control.NextHeatAsync(context.Caller(), boxId, sessionId, cancellationToken)));

        live.MapPost("/{sessionId:guid}/close", async (Guid boxId, Guid sessionId, HttpContext context, LiveControl control, CancellationToken cancellationToken) =>
            Snapshot(await control.CloseAsync(context.Caller(), boxId, sessionId, cancellationToken)));

        live.MapPut("/{sessionId:guid}/heats", async (Guid boxId, Guid sessionId, LiveHeatsRequest request, HttpContext context, LiveControl control, CancellationToken cancellationToken) =>
            Snapshot(await control.AssignHeatsAsync(
                context.Caller(),
                boxId,
                sessionId,
                [.. (request.Assignments ?? []).Select(assignment => (assignment.UserId, assignment.Heat))],
                cancellationToken)));

        live.MapPost("/{sessionId:guid}/heats/auto", async (Guid boxId, Guid sessionId, LiveAutoHeatsRequest request, HttpContext context, LiveControl control, CancellationToken cancellationToken) =>
            Snapshot(await control.AutoHeatsAsync(context.Caller(), boxId, sessionId, request.By == LiveHeatOrders.Category, cancellationToken)));

        live.MapPost("/{sessionId:guid}/participants", async (Guid boxId, Guid sessionId, LiveParticipantRequest request, HttpContext context, LiveControl control, CancellationToken cancellationToken) =>
            Snapshot(await control.AddAsync(context.Caller(), boxId, sessionId, request.UserId, cancellationToken)));

        live.MapDelete("/{sessionId:guid}/participants/{userId:guid}", async (Guid boxId, Guid sessionId, Guid userId, HttpContext context, LiveControl control, CancellationToken cancellationToken) =>
            Snapshot(await control.RemoveAsync(context.Caller(), boxId, sessionId, userId, cancellationToken)));

        live.MapPost("/{sessionId:guid}/screens", async (Guid boxId, Guid sessionId, PairScreenRequest request, HttpContext context, LiveControl control, CancellationToken cancellationToken) =>
        {
            Outcome<ScreenView> outcome = await control.PairScreenAsync(context.Caller(), boxId, sessionId, request.Code, cancellationToken);
            return outcome.Succeeded
                ? Http.Ok(new ScreenResponse(outcome.Value!.Id, outcome.Value.PairedAt))
                : Problems.For(outcome.Error!.Value, outcome.Details);
        }).RequireRateLimiting(ScreenPairLimit);

        live.MapDelete("/{sessionId:guid}/screens/{screenId:guid}", async (Guid boxId, Guid sessionId, Guid screenId, HttpContext context, LiveControl control, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await control.DisconnectScreenAsync(context.Caller(), boxId, sessionId, screenId, cancellationToken)));
    }

    private static void MapAthletes(RouteGroupBuilder live)
    {
        live.MapGet("/me", async (Guid sessionId, HttpContext context, LiveAthletes athletes, CancellationToken cancellationToken) =>
            Me(await athletes.MeAsync(context.Caller(), sessionId, cancellationToken)));

        live.MapPost("/join", async (Guid sessionId, HttpContext context, LiveAthletes athletes, CancellationToken cancellationToken) =>
            Me(await athletes.JoinAsync(context.Caller(), sessionId, cancellationToken)));

        live.MapPost("/leave", async (Guid sessionId, HttpContext context, LiveAthletes athletes, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await athletes.LeaveAsync(context.Caller(), sessionId, cancellationToken)));

        live.MapPost("/ready", async (Guid sessionId, LiveReadyRequest request, HttpContext context, LiveAthletes athletes, CancellationToken cancellationToken) =>
            Me(await athletes.ReadyAsync(context.Caller(), sessionId, request.Ready, cancellationToken)));

        live.MapPost("/samples", async (Guid sessionId, LiveSampleRequest request, HttpContext context, LiveAthletes athletes, CancellationToken cancellationToken) =>
            Me(await athletes.SampleAsync(context.Caller(), sessionId, ToSample(request), cancellationToken)));
    }

    private static void MapScreen(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/v1/tv", (LiveScreenAccess screens) =>
            screens.Start() is { } started
                ? Http.Ok(new ScreenPairingResponse(started.Code, started.Token, started.ExpiresAt))
                : Problems.Code(StatusCodes.Status503ServiceUnavailable, "screens_busy"))
            .AllowAnonymous()
            .RequireRateLimiting(ScreenStartLimit)
            .WithTags("Live");

        endpoints.MapGet("/v1/tv", async (HttpContext context, LiveScreenAccess screens, CancellationToken cancellationToken) =>
        {
            ScreenAnswer? answer = await screens.ShowAsync(context.Request.Headers[ScreenTokenHeader].FirstOrDefault(), cancellationToken);
            return answer is null
                ? Problems.For(AccountError.NotFound)
                : Http.Ok(new ScreenStateResponse(answer.Live is not null, answer.Code, answer.CodeExpiresAt, answer.Live is null ? null : ToResponse(answer.Live, forScreen: true)));
        }).AllowAnonymous().WithTags("Live");

        TvPage.Map(endpoints);
    }

    private static IResult Snapshot(Outcome<LiveSnapshot> outcome)
        => outcome.Succeeded ? Http.Ok(ToResponse(outcome.Value!, forScreen: false)) : Problems.For(outcome.Error!.Value, outcome.Details);

    private static IResult Me(Outcome<LiveMe> outcome)
    {
        if (!outcome.Succeeded)
        {
            return Problems.For(outcome.Error!.Value, outcome.Details);
        }

        LiveMe me = outcome.Value!;
        return Http.Ok(new LiveMeResponse(me.SessionId, me.WodId, From(me.Mode), From(me.Phase), me.ServerNow, me.StartsAt, me.Heat, me.CurrentHeat, me.MyTurn, me.Ready, me.FalseStart));
    }

    /// <summary>The snapshot as sent: a screen gets no user ids and no list of screens.</summary>
    internal static LiveSnapshotResponse ToResponse(LiveSnapshot snapshot, bool forScreen)
    {
        LiveSessionView session = snapshot.Session;
        Guid? Id(Guid userId) => forScreen ? null : userId;
        return new LiveSnapshotResponse(
            session.Id,
            From(session.Mode),
            From(session.Phase),
            From(session.View),
            new LiveWodResponse(
                session.Wod.Id,
                session.Wod.Title,
                ResultMapping.From(session.Wod.Scoring),
                session.Wod.Segments,
                session.Wod.ClosesAt,
                [.. session.Wod.Machines.Select(machine => ResultMapping.From(machine)!)],
                [.. session.Wod.Pieces.Select(piece => new LivePieceResponse(
                    ResultMapping.From(piece.Machine),
                    piece.Movement,
                    piece.Activity,
                    ResultMapping.From(piece.TargetKind),
                    piece.TargetValue,
                    piece.EstimateMs))]),
            session.ServerNow,
            session.StartsAt,
            session.CurrentHeat,
            session.HeatCount,
            session.Lanes,
            session.Participants,
            [.. session.Athletes.Select(row => new LiveAthleteResponse(
                Id(row.Athlete.UserId),
                row.Athlete.Name,
                AthleteMapping.From(row.Athlete.Sex),
                row.Athlete.AgeBand,
                row.Athlete.Heat,
                row.Athlete.Lane,
                row.Position,
                row.Athlete.Ready,
                row.Signal,
                row.Last?.Started ?? false,
                row.Finished,
                row.FalseStart,
                row.Last?.OverRateCap ?? false,
                ResultMapping.From(row.Last?.Machine),
                row.Last?.SegmentIndex ?? 0,
                row.Last?.SegmentCount ?? session.Wod.Segments,
                row.Last?.Station,
                row.Last?.ElapsedMs ?? 0,
                row.Last?.Meters ?? 0,
                row.Last?.Calories ?? 0,
                row.Last?.PaceMs,
                row.Last?.Watts,
                row.Last?.StrokeRate,
                row.Last?.HeartRate,
                row.Last?.HeartZone,
                row.Last?.Progress ?? 0,
                row.GapMeters,
                row.GapMs,
                row.Last?.SegmentShare))],
            [.. session.Heats.Select(heat => new LiveHeatResponse(
                heat.Number,
                heat.Done,
                [.. heat.Athletes.Select(entry => new LiveHeatEntryResponse(Id(entry.UserId), entry.Name, entry.Lane, entry.Ready, AthleteMapping.From(entry.Sex), entry.AgeBand))]))],
            session.LastHeat is null ? null : new LiveHeatResultResponse(
                session.LastHeat.Number,
                [.. session.LastHeat.Places.Select(place => new LiveHeatPlaceResponse(place.Position, Id(place.UserId), place.Name, place.Finished, place.FalseStart, place.ElapsedMs, place.Meters, place.Calories))]),
            [.. snapshot.Ranking.Select(row => new LiveRankingRowResponse(
                row.Position,
                Id(row.UserId),
                row.Name,
                row.Scaled,
                AthleteMapping.From(row.Sex),
                row.AgeBand,
                row.IsFinished,
                ResultMapping.Milliseconds(row.TotalTime),
                row.CompletedSegments,
                row.PartialWork,
                row.TotalMeters,
                row.TotalCalories))],
            snapshot.RankingHidden,
            forScreen ? [] : [.. snapshot.Screens.Select(screen => new ScreenResponse(screen.Id, screen.PairedAt))],
            forScreen ? [] : [.. session.Inside.Select(entry => new LiveHeatEntryResponse(entry.UserId, entry.Name, entry.Lane, entry.Ready, AthleteMapping.From(entry.Sex), entry.AgeBand))]);
    }

    private static LiveSample ToSample(LiveSampleRequest request) => new(
        request.Started,
        request.Finished,
        ResultMapping.ToMachine(request.Machine),
        request.SegmentIndex,
        request.SegmentCount,
        request.Station,
        request.ElapsedMs,
        request.Meters,
        request.Calories,
        request.PaceMs,
        request.Watts,
        request.StrokeRate,
        request.HeartRate,
        request.HeartZone,
        request.Progress,
        request.OverRateCap,
        request.SegmentShare);

    /// <summary>The mode from its word; an unknown word becomes a mode that does not exist, which the use case refuses.</summary>
    private static LiveMode ToMode(string? mode) => mode switch
    {
        LiveModes.Free => LiveMode.Free,
        LiveModes.Together => LiveMode.Together,
        LiveModes.Heats => LiveMode.Heats,
        _ => (LiveMode)(-1),
    };

    private static string From(LiveMode mode) => mode switch
    {
        LiveMode.Together => LiveModes.Together,
        LiveMode.Heats => LiveModes.Heats,
        _ => LiveModes.Free,
    };

    private static string From(LivePhase phase) => phase switch
    {
        LivePhase.Preparing => LivePhases.Preparing,
        LivePhase.Countdown => LivePhases.Countdown,
        LivePhase.Racing => LivePhases.Racing,
        LivePhase.HeatDone => LivePhases.HeatDone,
        LivePhase.Closed => LivePhases.Closed,
        _ => LivePhases.Waiting,
    };

    private static string From(LiveView view) => view switch
    {
        LiveView.Cards => LiveViews.Cards,
        LiveView.Race => LiveViews.Race,
        LiveView.Between => LiveViews.Between,
        LiveView.Podium => LiveViews.Podium,
        _ => LiveViews.Day,
    };
}
