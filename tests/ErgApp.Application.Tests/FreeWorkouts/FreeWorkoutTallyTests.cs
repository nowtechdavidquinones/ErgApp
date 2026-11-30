using ErgApp.Application.Ergs;
using ErgApp.Application.FreeWorkouts;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

using Microsoft.Extensions.Time.Testing;

namespace ErgApp.Application.Tests.FreeWorkouts;

public sealed class FreeWorkoutTallyTests
{
    private static readonly DateTimeOffset s_start = new(2026, 11, 30, 18, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _clock = new(s_start);
    private readonly FreeWorkoutTally _tally;

    public FreeWorkoutTallyTests()
    {
        _tally = new FreeWorkoutTally(_clock);
    }

    [Fact]
    public void Observe_OnePiece_AddsUpWhatTheMonitorCounts()
    {
        Row(seconds: 30, meters: 120, calories: 8);
        Row(seconds: 60, meters: 250, calories: 16);

        Assert.Equal(TimeSpan.FromSeconds(60), _tally.TotalTime);
        Assert.Equal(250, _tally.TotalMeters);
        Assert.Equal(16, _tally.TotalCalories);
        Assert.Equal(1, _tally.Pieces);
    }

    [Fact]
    public void Observe_TheMonitorStartingFromZeroAgain_KeepsTheFirstPieceAndStartsAnother()
    {
        Row(seconds: 60, meters: 250);
        Row(seconds: 5, meters: 15);
        Row(seconds: 30, meters: 120);

        Assert.Equal(2, _tally.Pieces);
        Assert.Equal(370, _tally.TotalMeters);
        Assert.Equal(TimeSpan.FromSeconds(90), _tally.TotalTime);
    }

    [Fact]
    public void Observe_AStillMonitor_IsNotAPiece()
    {
        Sample(MachineType.RowErg, seconds: 0, meters: 0);

        Assert.Equal(0, _tally.Pieces);
        Assert.False(_tally.HasWork);
    }

    [Fact]
    public void Close_WithTheMonitorFigures_KeepsThemForThePiece()
    {
        Row(seconds: 58, meters: 240);
        SegmentMeasurement fromMonitor = new(Distance.FromMeters(251), TimeSpan.FromSeconds(60.4), 17, 26, 190, 150);

        _tally.Close(MachineType.RowErg, fromMonitor);

        Assert.Equal(251, _tally.TotalMeters);
        Assert.Equal(TimeSpan.FromSeconds(60.4), _tally.TotalTime);
    }

    [Fact]
    public void ToCompletedWorkout_SeveralMachines_IsOneSegmentPerPieceAndTheTimeIsTheWorkDone()
    {
        Row(seconds: 120, meters: 500);
        _tally.Close(MachineType.RowErg, fromMonitor: null);
        _clock.Advance(TimeSpan.FromMinutes(1));
        Sample(MachineType.BikeErg, seconds: 180, meters: 1500);

        CompletedWorkout workout = _tally.ToCompletedWorkout("Entreno libre")!;

        Assert.Equal("Entreno libre", workout.Plan.Name);
        Assert.Equal([MachineType.RowErg, MachineType.BikeErg], workout.Plan.Segments.Select(segment => segment.Machine!.Value));
        Assert.Equal([new DistanceTarget(Distance.FromMeters(500)), new DistanceTarget(Distance.FromMeters(1500))], workout.Plan.Segments.Select(segment => segment.Target));
        Assert.Equal(TimeSpan.FromSeconds(300), workout.TotalTime);
        Assert.Equal(Distance.FromMeters(2000), workout.TotalDistance);
        Assert.True(workout.IsFinished);
    }

    [Fact]
    public void ToCompletedWorkout_AveragesWhatThePieceShowed()
    {
        _tally.Observe(MachineType.RowErg, new ErgSample(TimeSpan.FromSeconds(10), Distance.FromMeters(40), 24, 180, 140) { StrokeCount = 4, DragFactor = 120 });
        _tally.Observe(MachineType.RowErg, new ErgSample(TimeSpan.FromSeconds(20), Distance.FromMeters(90), 28, 220, 150) { StrokeCount = 9, DragFactor = 121 });

        SegmentMeasurement measurement = _tally.ToCompletedWorkout("Libre")!.Results[0].Measurement;

        Assert.Equal(26, measurement.AverageStrokeRate);
        Assert.Equal(200, measurement.AverageWatts);
        Assert.Equal(145, measurement.AverageHeartRate);
        Assert.Equal(9, measurement.Details.StrokeCount);
        Assert.Equal(220, measurement.Details.MaximumWatts);
        Assert.Equal(150, measurement.Details.MaximumHeartRate);
        Assert.Equal(121, measurement.Details.DragFactor);
    }

    [Fact]
    public void ToCompletedWorkout_WithoutAMetre_IsNothing()
    {
        Assert.Null(_tally.ToCompletedWorkout("Libre"));
    }

    private void Row(int seconds, int meters, int? calories = null) => Sample(MachineType.RowErg, seconds, meters, calories);

    private void Sample(MachineType machine, int seconds, int meters, int? calories = null)
    {
        _tally.Observe(machine, new ErgSample(TimeSpan.FromSeconds(seconds), Distance.FromMeters(meters), 26, 200, null, calories: calories));
    }
}
