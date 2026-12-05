using ErgApp.Contracts.V1.Wods;
using ErgApp.Server.Api.Security;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Rankings;
using ErgApp.Server.Application.Wods;
using ErgApp.Server.Domain.Results;
using ErgApp.Server.Domain.Wods;

using Http = Microsoft.AspNetCore.Http.Results;

namespace ErgApp.Server.Api.Endpoints;

/// <summary>A box's WODs and their rankings. Members see them; coaches plan them.</summary>
internal static class WodEndpoints
{
    public static IEndpointRouteBuilder MapWodEndpoints(this IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder wods = endpoints.MapGroup("/v1/boxes/{boxId:guid}/wods").WithTags("WODs");

        wods.MapGet("/", async (Guid boxId, DateOnly? from, DateOnly? to, HttpContext context, BoxWods boxWods, CancellationToken cancellationToken) =>
        {
            Outcome<IReadOnlyList<Wod>> outcome = await boxWods.ListAsync(context.Caller(), boxId, from, to, cancellationToken);
            return outcome.Succeeded
                ? Http.Ok<IReadOnlyList<WodResponse>>([.. outcome.Value!.Select(ToResponse)])
                : Problems.For(outcome.Error!.Value, outcome.Details);
        });

        // The box's WODs to reuse, the latest of each title (coaches only).
        wods.MapGet("/library", async (Guid boxId, string? search, HttpContext context, BoxWods boxWods, CancellationToken cancellationToken) =>
        {
            Outcome<IReadOnlyList<Wod>> outcome = await boxWods.LibraryAsync(context.Caller(), boxId, search, cancellationToken);
            return outcome.Succeeded
                ? Http.Ok<IReadOnlyList<WodResponse>>([.. outcome.Value!.Select(ToResponse)])
                : Problems.For(outcome.Error!.Value, outcome.Details);
        });

        wods.MapPost("/copy-week", async (Guid boxId, CopyWeekRequest request, HttpContext context, BoxWods boxWods, CancellationToken cancellationToken) =>
        {
            Outcome<WeekCopy> outcome = await boxWods.CopyWeekAsync(context.Caller(), boxId, request.FromMonday, request.ToMonday, cancellationToken);
            return outcome.Succeeded
                ? Http.Ok(new CopyWeekResponse([.. outcome.Value!.Copied.Select(ToResponse)], outcome.Value.Skipped))
                : Problems.For(outcome.Error!.Value, outcome.Details);
        });

        wods.MapGet("/open", async (Guid boxId, HttpContext context, BoxWods boxWods, CancellationToken cancellationToken) =>
        {
            Outcome<IReadOnlyList<Wod>> outcome = await boxWods.ListOpenAsync(context.Caller(), boxId, cancellationToken);
            return outcome.Succeeded
                ? Http.Ok<IReadOnlyList<WodResponse>>([.. outcome.Value!.Select(ToResponse)])
                : Problems.For(outcome.Error!.Value, outcome.Details);
        });

        wods.MapGet("/{wodId:guid}", async (Guid boxId, Guid wodId, HttpContext context, BoxWods boxWods, CancellationToken cancellationToken) =>
            Answer(await boxWods.GetAsync(context.Caller(), boxId, wodId, cancellationToken)));

        wods.MapPost("/", async (Guid boxId, WodRequest request, HttpContext context, BoxWods boxWods, CancellationToken cancellationToken) =>
        {
            Outcome<Wod> outcome = await boxWods.CreateAsync(context.Caller(), boxId, request.Day, ToInput(request), cancellationToken, request.OpensAt, request.ClosesAt);
            return outcome.Succeeded
                ? Http.Created($"/v1/boxes/{boxId}/wods/{outcome.Value!.Id}", ToResponse(outcome.Value))
                : Problems.For(outcome.Error!.Value, outcome.Details);
        });

        wods.MapPut("/{wodId:guid}", async (Guid boxId, Guid wodId, WodRequest request, HttpContext context, BoxWods boxWods, CancellationToken cancellationToken) =>
            Answer(await boxWods.ChangeAsync(context.Caller(), boxId, wodId, request.Day, ToInput(request), cancellationToken, request.OpensAt, request.ClosesAt)));

        wods.MapDelete("/{wodId:guid}", async (Guid boxId, Guid wodId, HttpContext context, BoxWods boxWods, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await boxWods.DeleteAsync(context.Caller(), boxId, wodId, cancellationToken)));

        wods.MapGet("/{wodId:guid}/ranking", async (Guid boxId, Guid wodId, string? sex, string? age, string? weight, string? origin, string? division, HttpContext context, WodRanking ranking, CancellationToken cancellationToken) =>
        {
            if (!TryDivision(division, out bool? scaled))
            {
                return Problems.For(AccountError.InvalidFilter);
            }

            RankingFilter filter = new(AthleteMapping.ToSex(sex), AthleteMapping.ToAgeBand(age), AthleteMapping.ToWeightClass(weight), ResultMapping.ToOrigin(origin), scaled);
            Outcome<WodStanding> outcome = await ranking.ExecuteAsync(context.Caller(), boxId, wodId, filter, cancellationToken);
            if (!outcome.Succeeded)
            {
                return Problems.For(outcome.Error!.Value);
            }

            WodStanding standing = outcome.Value!;
            return Http.Ok(new WodRankingResponse(
                ToResponse(standing.Wod),
                [.. standing.Rows.Select(row => ToRow(row, standing.LikesOf(row.Result.Id)))],
                standing.Mine is null ? null : ToRow(standing.Mine, standing.LikesOf(standing.Mine.Result.Id)),
                standing.Hidden,
                standing.AgeBands.Codes));
        });

        return endpoints;
    }

    /// <summary>Rx (false), scaled (true) or both (null) from the query's word; an unknown word is refused.</summary>
    private static bool TryDivision(string? division, out bool? scaled)
    {
        scaled = division switch
        {
            WodDivisions.Rx => false,
            WodDivisions.Scaled => true,
            _ => null,
        };
        return scaled is not null || string.IsNullOrEmpty(division);
    }

    private static IResult Answer(Outcome<Wod> outcome)
        => outcome.Succeeded ? Http.Ok(ToResponse(outcome.Value!)) : Problems.For(outcome.Error!.Value, outcome.Details);

    internal static WodInput ToInput(WodRequest request) => new(
        request.Title,
        request.Description,
        ResultMapping.ToScoring(request.Scoring),
        request.TransitionsIncluded,
        request.TimeCapMs is int cap ? TimeSpan.FromMilliseconds(cap) : null,
        [.. (request.Segments ?? []).Select(ToSegment)],
        request.Kind switch
        {
            null or "" or WodKinds.Daily => WodKind.Daily,
            WodKinds.Extra => WodKind.Extra,
            _ => (WodKind)ResultMapping.Unknown,
        },
        request.Attempts switch
        {
            null or "" or WodAttemptRules.Best => WodAttempts.Best,
            WodAttemptRules.First => WodAttempts.First,
            _ => (WodAttempts)ResultMapping.Unknown,
        },
        request.HideRanking);

    internal static WodSegmentInput ToSegment(WodSegmentDto segment) => new(
        ResultMapping.ToMachine(segment.Machine),
        segment.Activity,
        ResultMapping.ToTarget(segment.Target),
        segment.TargetValue,
        segment.RestAfterMs is int rest ? TimeSpan.FromMilliseconds(rest) : null,
        segment.TargetStrokeRate,
        segment.Note,
        segment.Movement,
        segment.LoadKg,
        segment.StrokeRateCap,
        ToPaceKind(segment.PaceKind),
        segment.PaceMs,
        segment.PaceMarginMs,
        ToPowerKind(segment.PowerKind),
        segment.PowerValue,
        segment.PowerMarginPercent);

    internal static WodSegmentDto ToDto(WodSegmentInput segment) => new(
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
        FromPaceKind(segment.PaceKind),
        segment.PaceMs,
        segment.PaceMarginMs,
        FromPowerKind(segment.PowerKind),
        segment.PowerValue,
        segment.PowerMarginPercent);

    internal static PaceKind? ToPaceKind(string? kind) => kind switch
    {
        null or "" => null,
        PaceKinds.Fixed => PaceKind.Fixed,
        PaceKinds.FromBest2K => PaceKind.FromBest2K,
        _ => (PaceKind)ResultMapping.Unknown,
    };

    internal static PowerKind? ToPowerKind(string? kind) => kind switch
    {
        null or "" => null,
        PowerKinds.Watts => PowerKind.Watts,
        PowerKinds.FromFtp => PowerKind.FromFtp,
        _ => (PowerKind)ResultMapping.Unknown,
    };

    internal static string? FromPowerKind(PowerKind? kind) => kind switch
    {
        PowerKind.Watts => PowerKinds.Watts,
        PowerKind.FromFtp => PowerKinds.FromFtp,
        _ => null,
    };

    internal static string? FromPaceKind(PaceKind? kind) => kind switch
    {
        PaceKind.Fixed => PaceKinds.Fixed,
        PaceKind.FromBest2K => PaceKinds.FromBest2K,
        _ => null,
    };

    private static WodResponse ToResponse(Wod wod) => new(
        wod.Id,
        wod.BoxId,
        wod.Day,
        wod.Title,
        wod.Description,
        ResultMapping.From(wod.Scoring),
        wod.TransitionsIncluded,
        wod.TimeCap is TimeSpan cap ? ResultMapping.Milliseconds(cap) : null,
        [.. wod.Segments.OrderBy(segment => segment.Position).Select(segment => new WodSegmentDto(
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
            FromPaceKind(segment.PaceKind),
            segment.PaceMs,
            segment.PaceMarginMs,
            FromPowerKind(segment.PowerKind),
            segment.PowerValue,
            segment.PowerMarginPercent))],
        wod.OpensAt,
        wod.ClosesAt,
        wod.Kind == WodKind.Extra ? WodKinds.Extra : WodKinds.Daily,
        wod.Attempts == WodAttempts.First ? WodAttemptRules.First : WodAttemptRules.Best,
        wod.HidesRankingUntilClosed);

    private static WodRankingRowResponse ToRow(WodRankingRow row, LikeSummary likes) => new(
        row.Position,
        row.Athlete.UserId,
        row.Athlete.DisplayName,
        AthleteMapping.From(row.Athlete.Sex),
        row.Athlete.AgeBand,
        AthleteMapping.From(row.Athlete.WeightClass),
        row.Result.Id,
        ResultMapping.From(row.Result.Origin),
        row.Result.IsFinished,
        ResultMapping.Milliseconds(row.Result.TotalTime),
        row.Result.CompletedSegments,
        row.Result.PartialWork,
        row.Result.TotalMeters,
        row.Result.TotalCalories,
        likes.Count,
        likes.Mine,
        row.Result.IsScaled);
}
