using ErgApp.Contracts.V1.Results;
using ErgApp.Server.Domain.Results;

namespace ErgApp.Server.Api.Endpoints;

/// <summary>Between the contract's words and milliseconds and the server's types. An unknown word becomes a value the checks refuse.</summary>
internal static class ResultMapping
{
    internal const int Unknown = -1;

    public static ResultInput ToInput(UploadResultRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new ResultInput(
            request.Name,
            ToOrigin(request.Origin) ?? (ResultOrigin)Unknown,
            ToScoring(request.Scoring),
            request.TransitionsIncluded,
            request.PlannedSegments,
            request.IsInterrupted,
            request.StartedAt,
            [.. (request.Segments ?? []).Select(ToSegment)],
            request.Scaled,
            request.Hidden);
    }

    public static ResultResponse ToResponse(WorkoutResult result, string? displayName)
    {
        ArgumentNullException.ThrowIfNull(result);
        return new ResultResponse(
            ToSummary(result, displayName),
            result.TransitionsIncluded,
            result.IsInterrupted,
            result.FinishedAt,
            Milliseconds(result.ActiveTime),
            result.ReviewNote,
            result.ReviewedAt,
            [.. result.Segments.OrderBy(segment => segment.Position).Select(FromSegment)]);
    }

    /// <summary>A page, with where the next one starts when this one is full.</summary>
    public static ResultsPageResponse ToPage(IReadOnlyList<(WorkoutResult Result, string? DisplayName)> rows, int requested)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return new ResultsPageResponse(
            [.. rows.Select(row => ToSummary(row.Result, row.DisplayName))],
            rows.Count > 0 && rows.Count >= Math.Clamp(requested, 1, Application.Results.MyResults.LargestPage) ? rows[^1].Result.StartedAt : null);
    }

    private static ResultSummaryResponse ToSummary(WorkoutResult result, string? displayName) => new(
        result.Id,
        result.UserId,
        displayName,
        result.BoxId,
        result.Name,
        result.Origin == ResultOrigin.Manual ? ResultOrigins.Manual : ResultOrigins.Monitor,
        result.Scoring switch
        {
            ResultScoring.Intervals => ResultScorings.Intervals,
            ResultScoring.Amrap => ResultScorings.Amrap,
            ResultScoring.Free => ResultScorings.Free,
            _ => ResultScorings.ForTime,
        },
        result.StartedAt,
        result.IsFinished,
        Milliseconds(result.TotalTime),
        result.TotalMeters,
        result.TotalCalories,
        result.CompletedSegments,
        result.PlannedSegments,
        result.PartialWork,
        result.Review switch
        {
            ResultReview.Pending => ResultReviews.Pending,
            ResultReview.Approved => ResultReviews.Approved,
            ResultReview.Rejected => ResultReviews.Rejected,
            ResultReview.Disqualified => ResultReviews.Disqualified,
            _ => ResultReviews.NotNeeded,
        },
        result.HasPhoto,
        result.WodId,
        result.IsScaled,
        result.IsHidden,
        result.Suspicions?.Split(',', StringSplitOptions.RemoveEmptyEntries),
        result.IsSigned,
        result.BrokeRateCap,
        result.IsArchived);

    public static ErgMachine? ToMachine(string? machine) => machine switch
    {
        null => null,
        ResultMachines.Row => ErgMachine.Row,
        ResultMachines.Ski => ErgMachine.Ski,
        ResultMachines.Bike => ErgMachine.Bike,
        _ => (ErgMachine)Unknown,
    };

    public static SegmentTargetKind ToTarget(string? target) => target switch
    {
        ResultTargets.None => SegmentTargetKind.None,
        ResultTargets.Meters => SegmentTargetKind.Meters,
        ResultTargets.Time => SegmentTargetKind.Time,
        ResultTargets.Calories => SegmentTargetKind.Calories,
        ResultTargets.Repetitions => SegmentTargetKind.Repetitions,
        _ => (SegmentTargetKind)Unknown,
    };

    public static ResultScoring ToScoring(string? scoring) => scoring switch
    {
        ResultScorings.ForTime => ResultScoring.ForTime,
        ResultScorings.Intervals => ResultScoring.Intervals,
        ResultScorings.Amrap => ResultScoring.Amrap,
        ResultScorings.Free => ResultScoring.Free,
        _ => (ResultScoring)Unknown,
    };

    public static ResultOrigin? ToOrigin(string? origin) => origin switch
    {
        null or "" => null,
        ResultOrigins.Monitor => ResultOrigin.Monitor,
        ResultOrigins.Manual => ResultOrigin.Manual,
        _ => (ResultOrigin)Unknown,
    };

    public static string? From(ErgMachine? machine) => machine switch
    {
        ErgMachine.Row => ResultMachines.Row,
        ErgMachine.Ski => ResultMachines.Ski,
        ErgMachine.Bike => ResultMachines.Bike,
        _ => null,
    };

    public static string From(SegmentTargetKind target) => target switch
    {
        SegmentTargetKind.Meters => ResultTargets.Meters,
        SegmentTargetKind.Time => ResultTargets.Time,
        SegmentTargetKind.Calories => ResultTargets.Calories,
        SegmentTargetKind.Repetitions => ResultTargets.Repetitions,
        _ => ResultTargets.None,
    };

    public static string From(ResultScoring scoring) => scoring switch
    {
        ResultScoring.Intervals => ResultScorings.Intervals,
        ResultScoring.Amrap => ResultScorings.Amrap,
        ResultScoring.Free => ResultScorings.Free,
        _ => ResultScorings.ForTime,
    };

    public static string From(ResultOrigin origin) => origin == ResultOrigin.Manual ? ResultOrigins.Manual : ResultOrigins.Monitor;

    public static int Milliseconds(TimeSpan time) => (int)Math.Round(time.TotalMilliseconds);

    private static SegmentInput ToSegment(ResultSegmentDto segment) => new(
        ToMachine(segment.Machine),
        segment.Activity,
        ToTarget(segment.Target),
        segment.TargetValue,
        segment.StartedAt,
        TimeSpan.FromMilliseconds(segment.ElapsedMs),
        segment.Meters,
        segment.Calories,
        segment.AverageStrokeRate,
        segment.AverageWatts,
        segment.AverageHeartRate,
        segment.StrokeCount,
        segment.DragFactor,
        segment.MaximumWatts,
        segment.MaximumHeartRate,
        segment.IsPartial,
        segment.Movement,
        segment.LoadKg,
        segment.Repetitions,
        segment.Trace is null ? null : new SegmentTrace(segment.Trace, StrokeTraces.TryDecode(segment.Trace, out IReadOnlyList<StrokeTracePoint> points)
            ? [.. points.Select(point => new TraceSample(point.Tenths, point.Meters, point.Watts, point.StrokeRate, point.HeartRate))]
            : null),
        // A technique that does not read is left out; the result itself is fine without it.
        StrokeTechniques.TryDecode(segment.Technique, out StrokeTechniqueValues technique) ? StrokeTechniques.Encode(technique) : null);

    private static ResultSegmentDto FromSegment(ResultSegment segment) => new(
        segment.Machine switch
        {
            ErgMachine.Row => ResultMachines.Row,
            ErgMachine.Ski => ResultMachines.Ski,
            ErgMachine.Bike => ResultMachines.Bike,
            _ => null,
        },
        segment.Activity,
        From(segment.TargetKind),
        segment.TargetValue,
        segment.StartedAt,
        Milliseconds(segment.Elapsed),
        segment.Meters,
        segment.Calories,
        segment.AverageStrokeRate,
        segment.AverageWatts,
        segment.AverageHeartRate,
        segment.StrokeCount,
        segment.DragFactor,
        segment.MaximumWatts,
        segment.MaximumHeartRate,
        segment.IsPartial,
        segment.Movement,
        segment.LoadKilograms,
        segment.Repetitions,
        Technique: segment.Technique);
}
