using ErgApp.Application.Tests.Fakes;
using ErgApp.Application.Workouts;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

using Microsoft.Extensions.Time.Testing;

namespace ErgApp.Application.Tests.Workouts;

/// <summary>Consecutive segments on the same machine go to it as one piece, so the athlete never stops between them.</summary>
public sealed class WorkoutRunnerPiecesTests
{
    private static readonly DateTimeOffset s_start = new(2026, 11, 27, 17, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _clock = new(s_start);
    private readonly List<string> _activity = [];

    [Fact]
    public async Task RunAsync_MixedMachinesWithRepeats_GroupsOnlyTheSegmentsThatFollowEachOtherOnOneMachine()
    {
        WorkoutPlan plan = ForTime(Row(200), Ski(150), Ski(150), Row(200), Bike(1000), Bike(800));
        await using FakeErgConnection row = Erg(MachineType.RowErg);
        await using FakeErgConnection ski = Erg(MachineType.SkiErg);
        await using FakeErgConnection bike = Erg(MachineType.BikeErg);
        row.WillComplete(Measurement(200));
        ski.WillComplete(Measurement(150));
        ski.WillComplete(Measurement(150));
        row.WillComplete(Measurement(200));
        bike.WillComplete(Measurement(1000));
        bike.WillComplete(Measurement(800));

        CompletedWorkout workout = await Runner().RunAsync(plan, [row, ski, bike], progress: null, CancellationToken.None);

        Assert.Equal(6, workout.Results.Count);
        Assert.Equal([1, 1], row.PieceSizes);
        Assert.Equal([2], ski.PieceSizes);
        Assert.Equal([2], bike.PieceSizes);
        Assert.Equal([plan.Segments[4].Target, plan.Segments[5].Target], bike.ProgrammedTargets);
    }

    [Fact]
    public async Task RunAsync_SingleMachineWorkout_GoesToTheMachineAllAtOnceLikeIntervals()
    {
        WorkoutPlan plan = ForTime(Bike(1000), Bike(500), Bike(250));
        await using FakeErgConnection bike = Erg(MachineType.BikeErg);
        bike.WillComplete(Measurement(1000));
        bike.WillComplete(Measurement(500));
        bike.WillComplete(Measurement(250));

        CompletedWorkout workout = await Runner().RunAsync(plan, [bike], progress: null, CancellationToken.None);

        Assert.Equal(3, workout.Results.Count);
        Assert.Equal(["BikeErg programmed 3", "BikeErg finished", "BikeErg finished", "BikeErg finished"], _activity);
    }

    [Fact]
    public async Task RunAsync_RoundsOfOneSegmentOnOneMachine_AreOnePiece()
    {
        WorkoutPlan plan = new(WorkoutPlanId.New(), "4 x 500", [new WorkoutBlock([Row(500)], rounds: 4)], new ForTimeScoring(TransitionTiming.Included));
        await using FakeErgConnection row = Erg(MachineType.RowErg);
        for (int round = 0; round < 4; round++)
        {
            row.WillComplete(Measurement(500));
        }

        CompletedWorkout workout = await Runner().RunAsync(plan, [row], progress: null, CancellationToken.None);

        Assert.Equal(4, workout.Results.Count);
        Assert.Equal([4], row.PieceSizes);
    }

    [Fact]
    public async Task RunAsync_WhenTheMachineTakesOneSegmentAtATime_StillProgramsThemOneAfterAnother()
    {
        WorkoutPlan plan = ForTime(Row(500), Row(500));
        await using FakeErgConnection row = Erg(MachineType.RowErg, maximumSegments: 1);
        row.WillComplete(Measurement(500));
        row.WillComplete(Measurement(500));

        await Runner().RunAsync(plan, [row], progress: null, CancellationToken.None);

        Assert.Equal([1, 1], row.PieceSizes);
    }

    [Fact]
    public async Task RunAsync_LongerThanWhatTheMachineTakes_SplitsIntoPiecesOfItsMaximum()
    {
        WorkoutPlan plan = ForTime(Row(100), Row(100), Row(100), Row(100), Row(100));
        await using FakeErgConnection row = Erg(MachineType.RowErg, maximumSegments: 2);
        for (int segment = 0; segment < 5; segment++)
        {
            row.WillComplete(Measurement(100));
        }

        await Runner().RunAsync(plan, [row], progress: null, CancellationToken.None);

        Assert.Equal([2, 2, 1], row.PieceSizes);
    }

    [Fact]
    public async Task RunAsync_AmrapOnASingleMachine_SendsABatchAndTheTimeCapEndsIt()
    {
        WorkoutPlan plan = new(WorkoutPlanId.New(), "AMRAP bici", [new WorkoutBlock([new WorkoutSegment(MachineType.BikeErg, new CaloriesTarget(10))], rounds: 1)], new AmrapScoring(TimeSpan.FromMinutes(5)));
        await using FakeErgConnection bike = Erg(MachineType.BikeErg);
        bike.WillComplete(new SegmentMeasurement(Distance.FromMeters(400), TimeSpan.FromMinutes(2), 10, 70, 250, null));
        bike.WillComplete(new SegmentMeasurement(Distance.FromMeters(400), TimeSpan.FromMinutes(2), 10, 70, 250, null));
        bike.WillNeverFinish();
        bike.WhenTerminatedWillReport(new SegmentMeasurement(Distance.FromMeters(150), TimeSpan.FromMinutes(1), 4, 70, 240, null));

        Task<CompletedWorkout> running = Runner().RunAsync(plan, [bike], progress: null, CancellationToken.None);
        await bike.WaitingForever;
        _clock.Advance(TimeSpan.FromMinutes(1));
        CompletedWorkout workout = await running;

        Assert.Equal([50], bike.PieceSizes);
        Assert.Equal(3, workout.Results.Count);
        Assert.True(workout.Results[^1].IsPartial);
        Assert.Equal(2, workout.Score.CompletedRounds);
    }

    [Fact]
    public async Task RunAsync_IntervalsOnOneMachine_TheMonitorCountsTheRestsBetweenThemButNotAfterTheLast()
    {
        WorkoutSegment thirtyOn = new(MachineType.RowErg, new TimeTarget(TimeSpan.FromSeconds(30)), TimeSpan.FromSeconds(30));
        WorkoutPlan plan = new(WorkoutPlanId.New(), "30/30", [new WorkoutBlock([thirtyOn], rounds: 3)], new IntervalsScoring());
        await using FakeErgConnection row = Erg(MachineType.RowErg);
        for (int round = 0; round < 3; round++)
        {
            row.WillComplete(Measurement(150));
        }

        await Runner().RunAsync(plan, [row], progress: null, CancellationToken.None);

        Assert.Equal([TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30), TimeSpan.Zero], row.ProgrammedRests);
    }

    [Fact]
    public async Task RunAsync_ARestBeforeAnotherMachine_IsReportedForThePhoneToCount()
    {
        WorkoutSegment ski = new(MachineType.SkiErg, new DistanceTarget(Distance.FromMeters(250)), TimeSpan.FromSeconds(45));
        WorkoutPlan plan = ForTime(ski, Row(250));
        await using FakeErgConnection skiErg = Erg(MachineType.SkiErg);
        await using FakeErgConnection rowErg = Erg(MachineType.RowErg);
        skiErg.WillComplete(Measurement(250));
        rowErg.WillComplete(Measurement(250));
        RecordingProgress<WorkoutProgress> progress = new();

        await Runner().RunAsync(plan, [skiErg, rowErg], progress, CancellationToken.None);

        Assert.Equal([TimeSpan.Zero], skiErg.ProgrammedRests);
        WorkoutProgress afterSki = progress.Reports.Single(report => report.CompletedSegments == 1);
        Assert.Equal(afterSki.LastResult!.FinishedAt + TimeSpan.FromSeconds(45), afterSki.RestEndsAt);
        Assert.Null(progress.Reports[^1].RestEndsAt);
    }

    [Fact]
    public async Task RunAsync_ARestTheMachineCounts_IsShownWhenItStarts_AndTheSegmentEndsThen()
    {
        WorkoutSegment interval = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(300)), TimeSpan.FromMinutes(1));
        WorkoutPlan plan = new(WorkoutPlanId.New(), "3 x 300", [new WorkoutBlock([interval], rounds: 3)], new ForTimeScoring(TransitionTiming.Included));
        await using FakeErgConnection row = Erg(MachineType.RowErg);
        row.WillCompleteAfterItsRest(Measurement(300), TimeSpan.FromMinutes(1));
        row.WillCompleteAfterItsRest(Measurement(300), TimeSpan.FromMinutes(1));
        row.WillComplete(Measurement(300));
        RecordingProgress<WorkoutProgress> progress = new();

        CompletedWorkout workout = await Runner().RunAsync(plan, [row], progress, CancellationToken.None);

        // The rest is shown the moment the machine starts it, with the next segment, before the segment arrives.
        WorkoutProgress firstRest = progress.Reports.First(report => report.RestEndsAt is not null);
        Assert.Equal(0, firstRest.CompletedSegments);
        Assert.Equal(workout.Results[0].FinishedAt + TimeSpan.FromMinutes(1), firstRest.RestEndsAt);

        // Each segment ends when its work did, not when the machine sent it a minute later, and the phone adds no rest of its own.
        Assert.Equal([TimeSpan.FromSeconds(75), TimeSpan.FromSeconds(75), TimeSpan.FromSeconds(75)], workout.Results.Select(result => result.FinishedAt - result.StartedAt));
        Assert.Equal(TimeSpan.FromMinutes(1), workout.Results[1].StartedAt - workout.Results[0].FinishedAt);
        Assert.Equal(TimeSpan.FromMinutes(1), workout.Results[2].StartedAt - workout.Results[1].FinishedAt);
        Assert.Equal(
            [workout.Results[0].FinishedAt + TimeSpan.FromMinutes(1), workout.Results[1].FinishedAt + TimeSpan.FromMinutes(1)],
            progress.Reports.Where(report => report.RestEndsAt is not null).Select(report => report.RestEndsAt!.Value));
    }

    [Fact]
    public async Task RunAsync_AManualSegmentAfterARest_StartsWhenTheRestEnds()
    {
        WorkoutSegment ski = new(MachineType.SkiErg, new DistanceTarget(Distance.FromMeters(250)), TimeSpan.FromSeconds(30));
        WorkoutPlan plan = ForTime(ski, new WorkoutSegment(new ManualActivity("Burpees"), new TimeTarget(TimeSpan.FromMinutes(1))), Row(250));
        await using FakeErgConnection skiErg = Erg(MachineType.SkiErg);
        await using FakeErgConnection rowErg = Erg(MachineType.RowErg);
        skiErg.WillComplete(Measurement(250));
        rowErg.WillComplete(Measurement(250), restBefore: TimeSpan.FromMinutes(2));

        CompletedWorkout workout = await Runner().RunAsync(plan, [skiErg, rowErg], progress: null, CancellationToken.None);

        Assert.Equal(workout.Results[0].FinishedAt + TimeSpan.FromSeconds(30), workout.Results[1].StartedAt);
    }

    [Fact]
    public async Task RunAsync_AWorkoutOfASingleSegment_GetsItsSplitOrAnAutomaticOne()
    {
        WorkoutSegment bike = new(MachineType.BikeErg, new TimeTarget(TimeSpan.FromHours(2)));
        await using FakeErgConnection bikeErg = Erg(MachineType.BikeErg);
        bikeErg.WillComplete(Measurement(60000));

        await Runner().RunAsync(ForTime(bike), [bikeErg], progress: null, CancellationToken.None);

        Assert.Equal([new TimeTarget(TimeSpan.FromMinutes(5))], bikeErg.ProgrammedSplits);
    }

    [Fact]
    public async Task RunAsync_AWorkoutOfSeveralSegments_HasNoSplits()
    {
        await using FakeErgConnection row = Erg(MachineType.RowErg);
        await using FakeErgConnection ski = Erg(MachineType.SkiErg);
        row.WillComplete(Measurement(2000));
        ski.WillComplete(Measurement(1000));

        await Runner().RunAsync(ForTime(Row(2000), Ski(1000)), [row, ski], progress: null, CancellationToken.None);

        Assert.Equal([null], row.ProgrammedSplits);
    }

    private WorkoutRunner Runner() => new(_clock);

    private FakeErgConnection Erg(MachineType machine, int maximumSegments = 50)
    {
        return new FakeErgConnection(machine, _clock, activityLog: _activity) { MaximumSegmentsPerProgram = maximumSegments };
    }

    private static WorkoutPlan ForTime(params WorkoutSegment[] segments)
    {
        return new WorkoutPlan(WorkoutPlanId.New(), "Box", [new WorkoutBlock(segments, rounds: 1)], new ForTimeScoring(TransitionTiming.Included));
    }

    private static WorkoutSegment Row(int meters) => new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(meters)));

    private static WorkoutSegment Ski(int meters) => new(MachineType.SkiErg, new DistanceTarget(Distance.FromMeters(meters)));

    private static WorkoutSegment Bike(int meters) => new(MachineType.BikeErg, new DistanceTarget(Distance.FromMeters(meters)));

    private static SegmentMeasurement Measurement(int meters)
    {
        return new SegmentMeasurement(Distance.FromMeters(meters), TimeSpan.FromSeconds(meters / 4.0), 10, 28, 200, null);
    }
}
