using ErgApp.Contracts.V1.Results;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;
using ErgApp.Infrastructure.Cloud;
using ErgApp.Infrastructure.Tests.Persistence;

namespace ErgApp.Infrastructure.Tests.Cloud;

public sealed class ResultUploadMappingTests
{
    private static readonly DateTimeOffset s_start = new(2026, 12, 1, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public void AMonitorWorkout_GoesUpWithItsIdTargetsAndFigures()
    {
        CompletedWorkout workout = StoredWorkouts.ForTime(s_start);
        Guid box = Guid.NewGuid();

        UploadResultRequest request = ResultUploadMapping.ToRequest(workout, box);

        Assert.Equal((workout.Id.Value, (Guid?)box, ResultOrigins.Monitor), (request.Id, request.BoxId, request.Origin));
        Assert.Equal(workout.Results.Count, request.Segments.Count);
        ResultSegmentDto first = request.Segments[0];
        SegmentResult done = workout.Results[0];
        Assert.Equal(done.Measurement.Distance.Meters, first.Meters);
        Assert.Equal((int)Math.Round(done.Measurement.ElapsedTime.TotalMilliseconds), first.ElapsedMs);
    }

    [Fact]
    public void ARunWithADistance_GoesUpAsANamedActivityWithoutTarget()
    {
        WorkoutSegment run = new(new ManualActivity("Correr"), new DistanceTarget(Distance.FromMeters(400)));
        WorkoutSegment row = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(500)));
        WorkoutPlan plan = new(WorkoutPlanId.New(), "Correr y remar", [new WorkoutBlock([run, row], rounds: 1)], new ForTimeScoring(TransitionTiming.Included));
        CompletedWorkout workout = new(CompletedWorkoutId.New(), plan, [new SegmentResult(run, s_start, SegmentMeasurement.ForManualActivity(TimeSpan.FromSeconds(95)))], s_start, isInterrupted: true);

        ResultSegmentDto segment = ResultUploadMapping.ToRequest(workout, null).Segments[0];

        Assert.Equal((null, "Correr 400 m", ResultTargets.None, 0), (segment.Machine, segment.Activity, segment.Target, segment.TargetValue));
    }

    [Fact]
    public void AManualEntry_GoesUpAsManual()
    {
        WorkoutSegment row = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(2000)));
        WorkoutPlan plan = new(WorkoutPlanId.New(), "Resultado a mano", [new WorkoutBlock([row], rounds: 1)], new ForTimeScoring(TransitionTiming.Included));
        CompletedWorkout workout = new(CompletedWorkoutId.New(), plan, [new SegmentResult(row, s_start, new SegmentMeasurement(Distance.FromMeters(2000), TimeSpan.FromMinutes(7), 120, 28, 230, null))], s_start)
        {
            IsManualEntry = true,
        };

        Assert.Equal(ResultOrigins.Manual, ResultUploadMapping.ToRequest(workout, null).Origin);
    }
}
