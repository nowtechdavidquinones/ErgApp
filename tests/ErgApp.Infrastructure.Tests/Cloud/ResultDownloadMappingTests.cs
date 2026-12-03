using ErgApp.Contracts.V1.Results;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;
using ErgApp.Infrastructure.Cloud;
using ErgApp.Infrastructure.Tests.Persistence;

namespace ErgApp.Infrastructure.Tests.Cloud;

public sealed class ResultDownloadMappingTests
{
    private static readonly DateTimeOffset s_start = new(2026, 11, 30, 18, 0, 0, TimeSpan.Zero);

    /// <summary>What the server would answer for a result the app sent: the same segments, with its own summary.</summary>
    private static ResultResponse AsServerHasIt(CompletedWorkout workout)
    {
        UploadResultRequest sent = ResultUploadMapping.ToRequest(workout, boxId: null);
        ResultSummaryResponse summary = new(
            sent.Id, Guid.NewGuid(), null, null, sent.Name, sent.Origin, sent.Scoring, sent.StartedAt, workout.IsFinished,
            (int)workout.TotalTime.TotalMilliseconds, workout.TotalDistance.Meters, workout.TotalCalories, workout.Results.Count, sent.PlannedSegments, 0, "not_needed", false, null);
        return new ResultResponse(summary, sent.TransitionsIncluded, sent.IsInterrupted, workout.FinishedAt, (int)workout.ActiveTime.TotalMilliseconds, null, null, sent.Segments);
    }

    [Fact]
    public void HowTheStrokesWent_GoesUpWithAMachineSegment_AndComesBackToANewPhone()
    {
        double[] curve = [.. Enumerable.Range(0, StrokeTechnique.CurvePoints).Select(index => Math.Round(Math.Sin(index / 31.0 * Math.PI), 3))];
        StrokeTechnique technique = new(42, 1.43, 520.4, 900.2, 990.6, TimeSpan.FromMilliseconds(800), TimeSpan.FromMilliseconds(1920), 745.3, curve);
        WorkoutSegment row = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(500)));
        WorkoutPlan plan = new(WorkoutPlanId.New(), "500 m", [new WorkoutBlock([row], rounds: 1)], new ForTimeScoring(TransitionTiming.Included));
        SegmentMeasurement measurement = new(Distance.FromMeters(500), TimeSpan.FromSeconds(98), 30, 28, 320, null) { Details = new SegmentDetails(42, 410, null, 120, technique) };
        CompletedWorkout workout = new(CompletedWorkoutId.New(), plan, [new SegmentResult(row, s_start, measurement)], s_start);

        string line = ResultUploadMapping.ToRequest(workout, boxId: null).Segments[0].Technique!;
        StrokeTechnique back = ResultDownloadMapping.ToWorkout(AsServerHasIt(workout))!.Results[0].Measurement.Details.Technique!;

        Assert.StartsWith("1|42|1430|520|900|991|800|1920|745|", line, StringComparison.Ordinal);
        Assert.Equal((42, 1.43, 520.0, 900.0, 991.0, 745.0), (back.Strokes, back.DriveLengthMeters, back.AverageForceNewtons, back.PeakForceNewtons, back.MaximumForceNewtons, back.WorkJoules));
        Assert.Equal((TimeSpan.FromMilliseconds(800), TimeSpan.FromMilliseconds(1920)), (back.DriveTime, back.RecoveryTime));
        Assert.Equal(curve, back.ForceCurve);
        Assert.All(ResultUploadMapping.ToRequest(StoredWorkouts.ForTime(s_start), boxId: null).Segments, segment => Assert.Null(segment.Technique));
    }

    [Theory]
    [InlineData("for_time")]
    [InlineData("amrap")]
    [InlineData("intervals")]
    public void AResultFromTheServer_ComesBackAsTheSameWorkout(string kind)
    {
        CompletedWorkout original = kind switch
        {
            "amrap" => StoredWorkouts.AmrapCutInTheBike(s_start),
            "intervals" => StoredWorkouts.ThirtyThirtyIntervals(s_start),
            _ => StoredWorkouts.ForTime(s_start),
        };

        CompletedWorkout back = ResultDownloadMapping.ToWorkout(AsServerHasIt(original))!;

        Assert.Equal(original.Id, back.Id);
        Assert.Equal((original.Results.Count, original.Plan.OneRound.Count), (back.Results.Count, back.Plan.OneRound.Count));
        Assert.Equal((original.TotalDistance, original.TotalCalories, original.IsFinished), (back.TotalDistance, back.TotalCalories, back.IsFinished));
        Assert.Equal(original.Results[0].Measurement.Details, back.Results[0].Measurement.Details);
    }

    [Fact]
    public void AResultThisVersionCannotRebuild_StaysOnTheServer()
    {
        ResultResponse odd = AsServerHasIt(StoredWorkouts.ForTime(s_start));
        ResultResponse unknown = odd with { Segments = [odd.Segments[0] with { Machine = "treadmill", Activity = null }] };

        Assert.Null(ResultDownloadMapping.ToWorkout(unknown));
    }
}
