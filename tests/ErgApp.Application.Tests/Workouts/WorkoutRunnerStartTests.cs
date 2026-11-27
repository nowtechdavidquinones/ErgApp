using ErgApp.Application.Tests.Fakes;
using ErgApp.Application.Workouts;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

using Microsoft.Extensions.Time.Testing;

namespace ErgApp.Application.Tests.Workouts;

/// <summary>The clock starts at the start signal (the end of the countdown), or at the first stroke if the athlete sets off first.</summary>
public sealed class WorkoutRunnerStartTests
{
    private static readonly DateTimeOffset s_start = new(2026, 11, 27, 18, 0, 0, TimeSpan.Zero);
    private static readonly WorkoutSegment s_row = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(500)));

    private readonly FakeTimeProvider _clock = new(s_start);

    [Fact]
    public async Task RunAsync_WithAStartSignal_ShowsTheFirstSegmentAndWaitsForIt()
    {
        WorkoutPlan plan = new("Remo", [s_row], TransitionTiming.Included);
        await using FakeErgConnection row = new(MachineType.RowErg, _clock);
        row.WillComplete(Measurement(TimeSpan.FromMinutes(2)), restBefore: TimeSpan.FromSeconds(30));
        RecordingProgress<WorkoutProgress> progress = new();
        WorkoutStart start = new();

        Task<CompletedWorkout> running = new WorkoutRunner(_clock).RunAsync(plan, [row], progress, CancellationToken.None, start);
        await WaitUntilAsync(() => progress.Reports.Count == 1);
        Assert.False(running.IsCompleted);
        _clock.Advance(TimeSpan.FromSeconds(20));
        start.Go(_clock.GetUtcNow());
        CompletedWorkout workout = await running.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(s_start.AddSeconds(20), workout.StartedAt);
    }

    [Fact]
    public async Task RunAsync_WhenTheAthleteSetsOffBeforeTheSignal_TheClockStartsWithTheFirstStroke()
    {
        WorkoutPlan plan = new("Remo", [s_row], TransitionTiming.Included);
        await using FakeErgConnection row = new(MachineType.RowErg, _clock);
        row.WillComplete(Measurement(TimeSpan.FromMinutes(2)));
        WorkoutStart start = new();
        start.Go(s_start.AddSeconds(10));

        CompletedWorkout workout = await new WorkoutRunner(_clock).RunAsync(plan, [row], progress: null, CancellationToken.None, start);

        Assert.Equal(workout.Results[0].StartedAt, workout.StartedAt);
        Assert.True(workout.StartedAt < s_start.AddSeconds(10));
    }

    [Fact]
    public async Task RunAsync_TheTimeCapCountsFromTheStartSignal()
    {
        WorkoutPlan plan = new(WorkoutPlanId.New(), "AMRAP", [new WorkoutBlock([s_row], rounds: 1)], new AmrapScoring(TimeSpan.FromMinutes(5)));
        await using FakeErgConnection row = new(MachineType.RowErg, _clock) { MaximumSegmentsPerProgram = 1 };
        row.WillNeverFinish();
        row.WhenTerminatedWillReport(new SegmentMeasurement(Distance.FromMeters(300), TimeSpan.FromMinutes(1), 10, 28, 200, null));
        WorkoutStart start = new();
        RecordingProgress<WorkoutProgress> progress = new();

        Task<CompletedWorkout> running = new WorkoutRunner(_clock).RunAsync(plan, [row], progress, CancellationToken.None, start);
        await WaitUntilAsync(() => progress.Reports.Count == 1);
        _clock.Advance(TimeSpan.FromMinutes(1));
        start.Go(_clock.GetUtcNow());
        await row.WaitingForever;
        _clock.Advance(TimeSpan.FromMinutes(4.5));
        Assert.False(running.IsCompleted);
        _clock.Advance(TimeSpan.FromMinutes(0.5));
        CompletedWorkout workout = await running.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(s_start.AddMinutes(1), workout.StartedAt);
        Assert.Equal(s_start.AddMinutes(6), workout.Results[^1].FinishedAt);
    }

    private static SegmentMeasurement Measurement(TimeSpan elapsedTime)
    {
        return new SegmentMeasurement(Distance.FromMeters(500), elapsedTime, 25, 28, 200, null);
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
