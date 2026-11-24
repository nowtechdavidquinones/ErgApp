using ErgApp.Application.Tests.Fakes;
using ErgApp.Application.Workouts;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

using Microsoft.Extensions.Time.Testing;

namespace ErgApp.Application.Tests.Workouts;

public sealed class WorkoutRunnerRoundsTests
{
    private static readonly DateTimeOffset s_start = new(2026, 11, 24, 17, 0, 0, TimeSpan.Zero);
    private static readonly WorkoutSegment s_ski = new(MachineType.SkiErg, new DistanceTarget(Distance.FromMeters(500)));
    private static readonly WorkoutSegment s_row = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(500)));
    private static readonly WorkoutSegment s_run = new(new ManualActivity("Correr"), new DistanceTarget(Distance.FromMeters(500)));

    private readonly FakeTimeProvider _clock = new(s_start);
    private readonly List<string> _activity = [];

    [Fact]
    public async Task RunAsync_WithRounds_RepeatsTheBlockAndPreparesEachMachineForItsNextRound()
    {
        WorkoutPlan plan = Plan(new ForTimeScoring(TransitionTiming.Included), rounds: 2, s_ski, s_row);
        await using FakeErgConnection ski = Erg(MachineType.SkiErg);
        await using FakeErgConnection row = Erg(MachineType.RowErg);
        ski.WillComplete(Measurement(TimeSpan.FromMinutes(2)));
        ski.WillComplete(Measurement(TimeSpan.FromMinutes(2)), restBefore: TimeSpan.FromSeconds(10));
        row.WillComplete(Measurement(TimeSpan.FromMinutes(2)), restBefore: TimeSpan.FromSeconds(10));
        row.WillComplete(Measurement(TimeSpan.FromMinutes(2)), restBefore: TimeSpan.FromSeconds(10));

        CompletedWorkout workout = await Runner().RunAsync(plan, [ski, row], progress: null, CancellationToken.None);

        Assert.Equal([s_ski, s_row, s_ski, s_row], workout.Results.Select(result => result.Segment));
        Assert.True(workout.IsFinished);
        Assert.Equal(
            ["SkiErg programmed", "RowErg programmed", "SkiErg finished", "SkiErg programmed", "RowErg finished", "RowErg programmed", "SkiErg finished", "RowErg finished"],
            _activity);
    }

    [Fact]
    public async Task RunAsync_AManualSegment_LastsUntilTheFirstStrokeOnTheNextMachine()
    {
        WorkoutPlan plan = Plan(new ForTimeScoring(TransitionTiming.Excluded), rounds: 1, s_ski, s_run, s_row);
        await using FakeErgConnection ski = Erg(MachineType.SkiErg);
        await using FakeErgConnection row = Erg(MachineType.RowErg);
        ski.WillComplete(Measurement(TimeSpan.FromMinutes(2)));
        row.WillComplete(Measurement(TimeSpan.FromMinutes(2)), restBefore: TimeSpan.FromMinutes(3));

        CompletedWorkout workout = await Runner().RunAsync(plan, [ski, row], progress: null, CancellationToken.None);

        SegmentResult run = workout.Results[1];
        Assert.Equal(s_run, run.Segment);
        Assert.Equal(s_start.AddMinutes(2), run.StartedAt);
        Assert.Equal(TimeSpan.FromMinutes(3), run.Measurement.ElapsedTime);
        Assert.Equal(run.FinishedAt, workout.Results[2].StartedAt);
        Assert.Equal(TimeSpan.FromMinutes(7), workout.TotalTime);
    }

    [Fact]
    public async Task RunAsync_Amrap_RepeatsUntilTheTimeCapAndKeepsThePartialSegment()
    {
        WorkoutPlan plan = Plan(new AmrapScoring(TimeSpan.FromMinutes(10)), rounds: 1, s_ski, s_row);
        await using FakeErgConnection ski = Erg(MachineType.SkiErg);
        await using FakeErgConnection row = Erg(MachineType.RowErg);
        ski.WillComplete(Measurement(TimeSpan.FromMinutes(2)));
        row.WillComplete(Measurement(TimeSpan.FromMinutes(2)));
        ski.WillComplete(Measurement(TimeSpan.FromMinutes(2)));
        row.WillComplete(Measurement(TimeSpan.FromMinutes(2)));
        ski.WillNeverFinish();
        ski.WhenTerminatedWillReport(new SegmentMeasurement(Distance.FromMeters(300), TimeSpan.FromMinutes(1.5), 12, 30, 220, null));

        Task<CompletedWorkout> running = Runner().RunAsync(plan, [ski, row], progress: null, CancellationToken.None);
        await ski.WaitingForever;
        _clock.Advance(TimeSpan.FromMinutes(2));
        CompletedWorkout workout = await running;

        Assert.Equal(5, workout.Results.Count);
        Assert.True(workout.Results[^1].IsPartial);
        Assert.Equal(s_start.AddMinutes(10), workout.Results[^1].FinishedAt);
        Assert.Equal(2, workout.Score.CompletedRounds);
        Assert.Equal(0, workout.Score.CompletedSegmentsInRound);
        Assert.Equal(new SegmentWork(300, WorkUnit.Meters), workout.Score.PartialWork);
        Assert.Equal(["SkiErg terminated", "RowErg terminated"], _activity.Where(entry => entry.EndsWith("terminated", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task RunAsync_WhenTheTimeCapArrivesMidRun_KeepsTheRunAsPartial()
    {
        WorkoutPlan plan = Plan(new AmrapScoring(TimeSpan.FromMinutes(5)), rounds: 1, s_ski, s_run, s_row);
        await using FakeErgConnection ski = Erg(MachineType.SkiErg);
        await using FakeErgConnection row = Erg(MachineType.RowErg);
        ski.WillComplete(Measurement(TimeSpan.FromMinutes(2)));
        row.WillNeverFinish();

        Task<CompletedWorkout> running = Runner().RunAsync(plan, [ski, row], progress: null, CancellationToken.None);
        await row.WaitingForever;
        _clock.Advance(TimeSpan.FromMinutes(3));
        CompletedWorkout workout = await running;

        SegmentResult run = workout.Results[^1];
        Assert.Equal(s_run, run.Segment);
        Assert.True(run.IsPartial);
        Assert.Equal(TimeSpan.FromMinutes(3), run.Measurement.ElapsedTime);
        Assert.Equal(1, workout.Score.CompletedSegments);
    }

    [Fact]
    public async Task RunAsync_WhenTheTimeCapArrivesBeforeAnySegment_Throws()
    {
        WorkoutPlan plan = Plan(new AmrapScoring(TimeSpan.FromMinutes(1)), rounds: 1, s_ski, s_row);
        await using FakeErgConnection ski = Erg(MachineType.SkiErg);
        await using FakeErgConnection row = Erg(MachineType.RowErg);
        ski.WillNeverFinish();

        Task<CompletedWorkout> running = Runner().RunAsync(plan, [ski, row], progress: null, CancellationToken.None);
        await ski.WaitingForever;
        _clock.Advance(TimeSpan.FromMinutes(1));

        await Assert.ThrowsAsync<InvalidOperationException>(() => running);
        Assert.Contains("RowErg terminated", _activity);
    }

    [Fact]
    public async Task RunAsync_WhenCancelled_ReleasesTheMachinesStillProgrammed()
    {
        WorkoutPlan plan = Plan(new ForTimeScoring(TransitionTiming.Included), rounds: 1, s_ski, s_row);
        await using FakeErgConnection ski = Erg(MachineType.SkiErg);
        await using FakeErgConnection row = Erg(MachineType.RowErg);
        ski.WillNeverFinish();
        using CancellationTokenSource cancellation = new();

        Task<CompletedWorkout> running = Runner().RunAsync(plan, [ski, row], progress: null, cancellation.Token);
        await ski.WaitingForever;
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
        Assert.Contains("SkiErg terminated", _activity);
        Assert.Contains("RowErg terminated", _activity);
    }

    [Fact]
    public async Task RunAsync_Amrap_ReportsProgressWithoutATotal()
    {
        WorkoutPlan plan = Plan(new AmrapScoring(TimeSpan.FromMinutes(3)), rounds: 1, s_ski, s_row);
        await using FakeErgConnection ski = Erg(MachineType.SkiErg);
        await using FakeErgConnection row = Erg(MachineType.RowErg);
        ski.WillComplete(Measurement(TimeSpan.FromMinutes(2)));
        row.WillNeverFinish();
        RecordingProgress<WorkoutProgress> progress = new();

        Task<CompletedWorkout> running = Runner().RunAsync(plan, [ski, row], progress, CancellationToken.None);
        await row.WaitingForever;
        _clock.Advance(TimeSpan.FromMinutes(1));
        await running;

        Assert.All(progress.Reports, report => Assert.Null(report.TotalSegments));
        Assert.Equal(new PlannedSegment(2, 1, 1, s_row), progress.Reports[1].Next);
        Assert.True(progress.Reports[^1].IsFinished);
    }

    private WorkoutRunner Runner()
    {
        return new WorkoutRunner(_clock);
    }

    private FakeErgConnection Erg(MachineType machine)
    {
        return new FakeErgConnection(machine, _clock, activityLog: _activity);
    }

    private static WorkoutPlan Plan(WorkoutScoring scoring, int rounds, params WorkoutSegment[] segments)
    {
        return new WorkoutPlan(WorkoutPlanId.New(), "Box", [new WorkoutBlock(segments, rounds)], scoring);
    }

    private static SegmentMeasurement Measurement(TimeSpan elapsedTime)
    {
        return new SegmentMeasurement(Distance.FromMeters(500), elapsedTime, 25, 28, 200, null);
    }
}
