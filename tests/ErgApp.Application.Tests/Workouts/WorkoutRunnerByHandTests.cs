using ErgApp.Application.Tests.Fakes;
using ErgApp.Application.Workouts;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

using Microsoft.Extensions.Time.Testing;

namespace ErgApp.Application.Tests.Workouts;

/// <summary>Stations no machine measures, closed by the athlete with «Done»; a run before a machine still closes by itself.</summary>
public sealed class WorkoutRunnerByHandTests
{
    private static readonly DateTimeOffset s_start = new(2026, 12, 2, 18, 0, 0, TimeSpan.Zero);
    private static readonly WorkoutSegment s_burpees = new(new ManualActivity("Burpees", "burpee"), new RepsTarget(15));
    private static readonly WorkoutSegment s_pullUps = new(new ManualActivity("Dominadas", "pull_up"), new RepsTarget(10));
    private static readonly WorkoutSegment s_snatch = new(new ManualActivity("Snatch", "snatch"), new RepsTarget(5)) { LoadKilograms = 40 };
    private static readonly WorkoutSegment s_run = new(new ManualActivity("Correr", Movements.Run), new DistanceTarget(Distance.FromMeters(400)));
    private static readonly WorkoutSegment s_row = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(500)));

    private readonly FakeTimeProvider _clock = new(s_start);
    private readonly ManualSteps _steps = new();

    [Fact]
    public async Task WithoutMachines_EachDoneClosesItsStation_WithItsTimeAndRepetitions()
    {
        WorkoutPlan plan = Plan(new ForTimeScoring(TransitionTiming.Included), s_burpees, s_pullUps);
        List<WorkoutProgress> progress = [];

        Task<CompletedWorkout> running = Runner().RunAsync(plan, [], new SynchronousProgress(progress), CancellationToken.None, manual: _steps);
        _steps.Done(s_start.AddSeconds(-5));
        await DoneAfterAsync(TimeSpan.FromSeconds(50));
        await DoneAfterAsync(TimeSpan.FromSeconds(40));
        CompletedWorkout workout = await running;

        Assert.True(workout.IsFinished);
        Assert.Equal([TimeSpan.FromSeconds(50), TimeSpan.FromSeconds(40)], workout.Results.Select(result => result.Measurement.ElapsedTime));
        Assert.Equal([15, 10], workout.Results.Select(result => result.Measurement.Repetitions ?? 0));
        Assert.Equal(TimeSpan.FromSeconds(90), workout.TotalTime);
        Assert.Equal(s_pullUps, progress[1].Next!.Segment);
    }

    [Fact]
    public async Task ARunBeforeAMachine_StillClosesWhenTheMachineStarts_AndTheLastStationClosesByHand()
    {
        WorkoutPlan plan = Plan(new ForTimeScoring(TransitionTiming.Included), s_run, s_row, s_burpees);
        await using FakeErgConnection row = new(MachineType.RowErg, _clock);
        row.WillComplete(new SegmentMeasurement(Distance.FromMeters(500), TimeSpan.FromMinutes(2), 25, 28, 200, null), restBefore: TimeSpan.FromMinutes(2));

        List<WorkoutProgress> progress = [];
        Task<CompletedWorkout> running = Runner().RunAsync(plan, [row], new SynchronousProgress(progress), CancellationToken.None, manual: _steps);
        await WaitUntilAsync(() => progress.Count >= 2);
        await DoneAfterAsync(TimeSpan.FromSeconds(45));
        CompletedWorkout workout = await running;

        Assert.Equal([s_run, s_row, s_burpees], workout.Results.Select(result => result.Segment));
        Assert.Equal(TimeSpan.FromMinutes(2), workout.Results[0].Measurement.ElapsedTime);
        Assert.Equal(TimeSpan.FromSeconds(45), workout.Results[2].Measurement.ElapsedTime);
        Assert.True(workout.IsFinished);
    }

    [Fact]
    public async Task AnAmrapWithoutMachines_CountsTheStations_AndAsksTheRepetitionsOfTheOneTheCapCuts()
    {
        WorkoutPlan plan = Plan(new AmrapScoring(TimeSpan.FromMinutes(5)), s_snatch, s_pullUps);
        WorkoutSegment? asked = null;
        _steps.AskRepetitions = (segment, _) =>
        {
            asked = segment;
            return Task.FromResult<int?>(7);
        };

        Task<CompletedWorkout> running = Runner().RunAsync(plan, [], progress: null, CancellationToken.None, manual: _steps);
        await DoneAfterAsync(TimeSpan.FromMinutes(1));
        await DoneAfterAsync(TimeSpan.FromMinutes(1));
        await DoneAfterAsync(TimeSpan.FromMinutes(1));
        await WaitBeforeAdvanceAsync();
        _clock.Advance(TimeSpan.FromMinutes(2));
        CompletedWorkout workout = await running;

        Assert.Equal(s_pullUps, asked);
        Assert.Equal(3, workout.Score.CompletedSegments);
        Assert.Equal((1, 1), (workout.Score.CompletedRounds, workout.Score.CompletedSegmentsInRound));
        Assert.Equal(new SegmentWork(7, WorkUnit.Repetitions), workout.Score.PartialWork);
        Assert.True(workout.Results[^1].IsPartial);
    }

    private async Task DoneAfterAsync(TimeSpan after)
    {
        await WaitBeforeAdvanceAsync();
        _clock.Advance(after);
        _steps.Done(_clock.GetUtcNow());
    }

    /// <summary>Lets the run reach its wait for the athlete before the clock moves, as on a real phone.</summary>
    private static Task WaitBeforeAdvanceAsync() => Task.Delay(50);

    private WorkoutRunner Runner() => new(_clock);

    private static WorkoutPlan Plan(WorkoutScoring scoring, params WorkoutSegment[] segments)
        => new(WorkoutPlanId.New(), "Híbrido", [new WorkoutBlock(segments, rounds: 1)], scoring);

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
        while (!condition())
        {
            await Task.Delay(10, timeout.Token);
        }
    }

    private sealed class SynchronousProgress(List<WorkoutProgress> reports) : IProgress<WorkoutProgress>
    {
        public void Report(WorkoutProgress value)
        {
            lock (reports)
            {
                reports.Add(value);
            }
        }
    }
}
