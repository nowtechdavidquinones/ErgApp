using System.Globalization;
using System.Runtime.CompilerServices;

using ErgApp.App.Bluetooth;
using ErgApp.App.Resources.Strings;
using ErgApp.App.Settings;
using ErgApp.Application.CompletedWorkouts;
using ErgApp.Application.Ergs;
using ErgApp.Application.HeartRate;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Tests.Fakes;

/// <summary>The texts in their base language and numbers the invariant way, whatever the machine running the tests.</summary>
internal static class TestCulture
{
    public static void Use()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
        AppResources.Culture = CultureInfo.InvariantCulture;
    }
}

internal static class Workouts
{
    public static readonly DateTimeOffset At = new(2026, 12, 1, 18, 0, 0, TimeSpan.Zero);

    /// <summary>0 m at the start, 40 m at 10 s, 100 m at 20 s.</summary>
    public static readonly StrokeTrace Trace = new([new TracePoint(TimeSpan.Zero, 0, 0, 0, null), new TracePoint(TimeSpan.FromSeconds(10), 40, 200, 28, null), new TracePoint(TimeSpan.FromSeconds(20), 100, 260, 30, null)]);

    public static WorkoutPlan Row2K(int? targetRate = null) => new(
        WorkoutPlanId.New(),
        "2k",
        [new WorkoutBlock([new WorkoutSegment(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(2000))) { TargetStrokeRate = targetRate }], rounds: 1)],
        new ForTimeScoring(TransitionTiming.Included));

    public static CompletedWorkout Done(WorkoutPlan plan, int seconds, StrokeTrace? trace = null, int daysAgo = 1)
    {
        DateTimeOffset at = At.AddDays(-daysAgo);
        SegmentResult result = new(plan.Segments[0], at, new SegmentMeasurement(Distance.FromMeters(2000), TimeSpan.FromSeconds(seconds), 100, 28, 250, null)) { Trace = trace };
        return new CompletedWorkout(CompletedWorkoutId.New(), plan, [result], at);
    }
}

internal sealed class FakeHistory(params CompletedWorkout[] workouts) : ICompletedWorkoutRepository
{
    private readonly List<CompletedWorkout> _workouts = [.. workouts];

    public Task SaveAsync(CompletedWorkout workout, CancellationToken cancellationToken)
    {
        _workouts.Add(workout);
        return Task.CompletedTask;
    }

    public Task<CompletedWorkout?> FindAsync(CompletedWorkoutId id, CancellationToken cancellationToken)
        => Task.FromResult(_workouts.FirstOrDefault(workout => workout.Id == id));

    public Task<IReadOnlyList<CompletedWorkout>> ListAsync(CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<CompletedWorkout>>(_workouts);

    public Task DeleteAsync(CompletedWorkoutId id, CancellationToken cancellationToken)
    {
        _workouts.RemoveAll(workout => workout.Id == id);
        return Task.CompletedTask;
    }
}

internal sealed class FakeHeartRateSettings : IHeartRateSettings
{
    public int? MaximumHeartRate { get; set; }

    public int? BirthYear { get; set; }

    public string? MonitorId { get; set; }

    public string? MonitorName { get; set; }

    public int? EffectiveMaximum(DateOnly today) => MaximumHeartRate ?? (BirthYear is int year ? HeartRateZones.EstimatedMaximum(today.Year - year) : null);
}

/// <summary>A strap that is never in reach.</summary>
internal sealed class NoMonitors : IHeartRateMonitors
{
    public async IAsyncEnumerable<HeartRateDevice> ScanAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await Task.CompletedTask;
        yield break;
    }

    public Task<IHeartRateLink> ConnectAsync(string deviceId, IProgress<int> heartRates, CancellationToken cancellationToken)
        => Task.FromException<IHeartRateLink>(new InvalidOperationException("Out of reach."));
}

internal sealed class FakeScanner(Func<CancellationToken, IAsyncEnumerable<DiscoveredErg>> scan) : IErgScanner
{
    public IAsyncEnumerable<DiscoveredErg> ScanAsync(CancellationToken cancellationToken) => scan(cancellationToken);
}

internal sealed class FakeReadiness(string? problem = null) : IBluetoothReadiness
{
    public Task<string?> FindProblemAsync() => Task.FromResult(problem);
}
