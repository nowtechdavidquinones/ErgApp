using ErgApp.Application.Tests.Fakes;
using ErgApp.Application.Workouts;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

using Microsoft.Extensions.Time.Testing;

namespace ErgApp.Application.Tests.Workouts;

public sealed class WorkoutRunnerTests
{
    private static readonly DateTimeOffset s_start = new(2026, 11, 24, 17, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _clock = new(s_start);

    [Fact]
    public async Task RunAsync_WithSingleSegment_ReturnsItsResult()
    {
        WorkoutSegment row = Segment(MachineType.RowErg, 500);
        WorkoutPlan plan = new("Remo", [row], TransitionTiming.Included);
        await using FakeErgConnection rowErg = new(MachineType.RowErg, _clock);
        rowErg.WillComplete(Measurement(500, TimeSpan.FromMinutes(2)));

        CompletedWorkout workout = await new WorkoutRunner(_clock).RunAsync(plan, [rowErg], progress: null, CancellationToken.None);

        SegmentResult result = Assert.Single(workout.Results);
        Assert.Equal(row, result.Segment);
        Assert.Equal(s_start, result.StartedAt);
        Assert.Equal(s_start.AddMinutes(2), result.FinishedAt);
    }

    [Fact]
    public async Task RunAsync_ProgramsEverySegmentOnItsMachine()
    {
        WorkoutPlan plan = new("Ski y remo", [Segment(MachineType.SkiErg, 500), Segment(MachineType.RowErg, 1000)], TransitionTiming.Included);
        await using FakeErgConnection skiErg = new(MachineType.SkiErg, _clock);
        await using FakeErgConnection rowErg = new(MachineType.RowErg, _clock);
        skiErg.WillComplete(Measurement(500, TimeSpan.FromMinutes(2)));
        rowErg.WillComplete(Measurement(1000, TimeSpan.FromMinutes(4)));

        await new WorkoutRunner(_clock).RunAsync(plan, [skiErg, rowErg], progress: null, CancellationToken.None);

        Assert.Equal([plan.Segments[0].Target], skiErg.ProgrammedTargets);
        Assert.Equal([plan.Segments[1].Target], rowErg.ProgrammedTargets);
    }

    [Fact]
    public async Task RunAsync_WhileTheMachineJustLeftIsReprogrammed_AlreadyShowsAndRunsTheNextMachine()
    {
        WorkoutPlan plan = new("Remo, bici, remo", [Segment(MachineType.RowErg, 500), Segment(MachineType.BikeErg, 1000), Segment(MachineType.RowErg, 500)], TransitionTiming.Included);
        await using FakeErgConnection rowErg = new(MachineType.RowErg, _clock);
        await using FakeErgConnection bikeErg = new(MachineType.BikeErg, _clock);
        rowErg.WillComplete(Measurement(500, TimeSpan.FromMinutes(2)));
        rowErg.WillComplete(Measurement(500, TimeSpan.FromMinutes(2)));
        bikeErg.WillComplete(Measurement(1000, TimeSpan.FromMinutes(2)));
        rowErg.WillBeSlowToReprogram();
        RecordingProgress<WorkoutProgress> progress = new();

        Task<CompletedWorkout> running = new WorkoutRunner(_clock).RunAsync(plan, [rowErg, bikeErg], progress, CancellationToken.None);
        await WaitUntilAsync(() => progress.Reports.Any(report => report.CompletedSegments == 2));

        Assert.False(running.IsCompleted);
        rowErg.HeldReprogramming!.SetResult();
        CompletedWorkout workout = await running.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(3, workout.Results.Count);
    }

    [Fact]
    public async Task RunAsync_MeasuresTheTransitionBetweenMachines()
    {
        WorkoutPlan plan = new("Ski y remo", [Segment(MachineType.SkiErg, 500), Segment(MachineType.RowErg, 500)], TransitionTiming.Included);
        await using FakeErgConnection skiErg = new(MachineType.SkiErg, _clock);
        await using FakeErgConnection rowErg = new(MachineType.RowErg, _clock);
        skiErg.WillComplete(Measurement(500, TimeSpan.FromMinutes(2)));
        rowErg.WillComplete(Measurement(500, TimeSpan.FromMinutes(2)), restBefore: TimeSpan.FromSeconds(20));

        CompletedWorkout workout = await new WorkoutRunner(_clock).RunAsync(plan, [skiErg, rowErg], progress: null, CancellationToken.None);

        Assert.Equal(TimeSpan.FromSeconds(20), workout.TransitionTime);
        Assert.Equal(TimeSpan.FromMinutes(4) + TimeSpan.FromSeconds(20), workout.TotalTime);
    }

    [Fact]
    public async Task RunAsync_WhenTheMonitorReportsMoreTimeThanTheClock_NeverOverlapsSegments()
    {
        WorkoutPlan plan = new("Remo y bici", [Segment(MachineType.RowErg, 500), Segment(MachineType.BikeErg, 1000)], TransitionTiming.Included);
        await using FakeErgConnection rowErg = new(MachineType.RowErg, _clock);
        await using FakeErgConnection bikeErg = new(MachineType.BikeErg, _clock);
        rowErg.WillComplete(Measurement(500, TimeSpan.FromMinutes(2)));
        bikeErg.WillComplete(Measurement(1000, TimeSpan.FromMinutes(2)), restBefore: TimeSpan.FromMilliseconds(-300));

        CompletedWorkout workout = await new WorkoutRunner(_clock).RunAsync(plan, [rowErg, bikeErg], progress: null, CancellationToken.None);

        Assert.Equal(workout.Results[0].FinishedAt, workout.Results[1].StartedAt);
        Assert.Equal(TimeSpan.Zero, workout.TransitionTime);
    }

    [Fact]
    public async Task RunAsync_PreparesEachMachineWithItsNextSegmentAsSoonAsItIsFree()
    {
        WorkoutSegment ski = Segment(MachineType.SkiErg, 500);
        WorkoutSegment row = Segment(MachineType.RowErg, 500);
        WorkoutPlan plan = new("Vueltas", [ski, row, ski, row], TransitionTiming.Included);
        List<string> activity = [];
        await using FakeErgConnection skiErg = new(MachineType.SkiErg, _clock, activityLog: activity);
        await using FakeErgConnection rowErg = new(MachineType.RowErg, _clock, activityLog: activity);
        skiErg.WillComplete(Measurement(500, TimeSpan.FromMinutes(2)));
        skiErg.WillComplete(Measurement(500, TimeSpan.FromMinutes(2)), restBefore: TimeSpan.FromSeconds(15));
        rowErg.WillComplete(Measurement(500, TimeSpan.FromMinutes(2)), restBefore: TimeSpan.FromSeconds(15));
        rowErg.WillComplete(Measurement(500, TimeSpan.FromMinutes(2)), restBefore: TimeSpan.FromSeconds(15));

        await new WorkoutRunner(_clock).RunAsync(plan, [skiErg, rowErg], progress: null, CancellationToken.None);

        Assert.Equal(
            [
                "SkiErg programmed",
                "RowErg programmed",
                "SkiErg finished",
                "SkiErg programmed",
                "RowErg finished",
                "RowErg programmed",
                "SkiErg finished",
                "RowErg finished",
            ],
            activity);
    }

    [Fact]
    public async Task RunAsync_WithConsecutiveSegmentsOnTheSameMachine_ProgramsThemOneAfterAnother()
    {
        WorkoutSegment row = Segment(MachineType.RowErg, 500);
        WorkoutPlan plan = new("Doble remo", [row, row], TransitionTiming.Excluded);
        List<string> activity = [];
        await using FakeErgConnection rowErg = new(MachineType.RowErg, _clock, activityLog: activity);
        rowErg.WillComplete(Measurement(500, TimeSpan.FromMinutes(2)));
        rowErg.WillComplete(Measurement(500, TimeSpan.FromMinutes(2)), restBefore: TimeSpan.FromSeconds(30));

        CompletedWorkout workout = await new WorkoutRunner(_clock).RunAsync(plan, [rowErg], progress: null, CancellationToken.None);

        Assert.Equal(["RowErg programmed", "RowErg finished", "RowErg programmed", "RowErg finished"], activity);
        Assert.Equal(TimeSpan.FromMinutes(4), workout.TotalTime);
    }

    [Fact]
    public async Task RunAsync_ReportsProgressAtTheStartAndAfterEverySegment()
    {
        WorkoutSegment ski = Segment(MachineType.SkiErg, 500);
        WorkoutSegment row = Segment(MachineType.RowErg, 1000);
        WorkoutPlan plan = new("Ski y remo", [ski, row], TransitionTiming.Included);
        await using FakeErgConnection skiErg = new(MachineType.SkiErg, _clock);
        await using FakeErgConnection rowErg = new(MachineType.RowErg, _clock);
        skiErg.WillComplete(Measurement(500, TimeSpan.FromMinutes(2)));
        rowErg.WillComplete(Measurement(1000, TimeSpan.FromMinutes(4)));
        RecordingProgress<WorkoutProgress> progress = new();

        CompletedWorkout workout = await new WorkoutRunner(_clock).RunAsync(plan, [skiErg, rowErg], progress, CancellationToken.None);

        Assert.Collection(
            progress.Reports,
            start => Assert.Equal(new WorkoutProgress(0, 2, null, plan.OneRound[0]), start),
            afterSki => Assert.Equal(new WorkoutProgress(1, 2, workout.Results[0], plan.OneRound[1]), afterSki),
            finished =>
            {
                Assert.Equal(new WorkoutProgress(2, 2, workout.Results[1], null), finished);
                Assert.True(finished.IsFinished);
            });
    }

    [Fact]
    public async Task RunAsync_WhenAMachineReconnectsDuringASegment_KeepsGoing()
    {
        WorkoutPlan plan = new("Ski y remo", [Segment(MachineType.SkiErg, 500), Segment(MachineType.RowErg, 500)], TransitionTiming.Included);
        List<string> activity = [];
        await using FakeErgConnection skiErg = new(MachineType.SkiErg, _clock, activityLog: activity);
        await using FakeErgConnection rowErg = new(MachineType.RowErg, _clock, activityLog: activity);
        skiErg.WillReconnectDuringNextSegment();
        skiErg.WillComplete(Measurement(500, TimeSpan.FromMinutes(2)));
        rowErg.WillComplete(Measurement(500, TimeSpan.FromMinutes(2)));

        CompletedWorkout workout = await new WorkoutRunner(_clock).RunAsync(plan, [skiErg, rowErg], progress: null, CancellationToken.None);

        Assert.Contains("SkiErg reconnecting", activity);
        Assert.Equal(2, workout.Results.Count);
        Assert.Equal(Distance.FromMeters(500), workout.Results[0].Measurement.Distance);
    }

    [Fact]
    public async Task RunAsync_WhenAMachineIsLost_InterruptsKeepingTheFinishedSegments()
    {
        WorkoutPlan plan = new(
            "Vueltas",
            [Segment(MachineType.SkiErg, 500), Segment(MachineType.RowErg, 500), Segment(MachineType.SkiErg, 500)],
            TransitionTiming.Included);
        await using FakeErgConnection skiErg = new(MachineType.SkiErg, _clock);
        await using FakeErgConnection rowErg = new(MachineType.RowErg, _clock, serialNumber: "430000077");
        skiErg.WillComplete(Measurement(500, TimeSpan.FromMinutes(2)));
        rowErg.WillLoseConnection();

        WorkoutInterruptedException interruption = await Assert.ThrowsAsync<WorkoutInterruptedException>(
            () => new WorkoutRunner(_clock).RunAsync(plan, [skiErg, rowErg], progress: null, CancellationToken.None));

        SegmentResult kept = Assert.Single(interruption.CompletedResults);
        Assert.Equal(plan.Segments[0], kept.Segment);
        Assert.Same(plan, interruption.Plan);
        Assert.Equal(MachineType.RowErg, interruption.ConnectionLost.Machine);
        Assert.Equal("430000077", interruption.ConnectionLost.SerialNumber);
        Assert.True(interruption.IncompleteWorkout?.IsInterrupted);
    }

    [Fact]
    public async Task RunAsync_WhenCancelledMidWorkout_StopsWithoutResult()
    {
        WorkoutPlan plan = new("Ski y remo", [Segment(MachineType.SkiErg, 500), Segment(MachineType.RowErg, 500)], TransitionTiming.Included);
        await using FakeErgConnection skiErg = new(MachineType.SkiErg, _clock);
        await using FakeErgConnection rowErg = new(MachineType.RowErg, _clock);
        skiErg.WillComplete(Measurement(500, TimeSpan.FromMinutes(2)));
        rowErg.WillNeverFinish();
        using CancellationTokenSource cancellation = new();

        Task<CompletedWorkout> run = new WorkoutRunner(_clock).RunAsync(plan, [skiErg, rowErg], progress: null, cancellation.Token);
        await rowErg.WaitingForever;
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
    }

    [Fact]
    public async Task RunAsync_WhenAlreadyCancelled_DoesNotProgramAnyMachine()
    {
        WorkoutPlan plan = new("Remo", [Segment(MachineType.RowErg, 500)], TransitionTiming.Included);
        await using FakeErgConnection rowErg = new(MachineType.RowErg, _clock);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new WorkoutRunner(_clock).RunAsync(plan, [rowErg], progress: null, new CancellationToken(canceled: true)));

        Assert.Empty(rowErg.ProgrammedTargets);
    }

    private static WorkoutSegment Segment(MachineType machine, int meters)
    {
        return new WorkoutSegment(machine, new DistanceTarget(Distance.FromMeters(meters)));
    }

    private static SegmentMeasurement Measurement(int meters, TimeSpan elapsedTime)
    {
        return new SegmentMeasurement(Distance.FromMeters(meters), elapsedTime, meters / 20, 28, 200, null);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
        while (!condition())
        {
            await Task.Delay(10, timeout.Token);
        }
    }
}
