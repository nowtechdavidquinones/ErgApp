using ErgApp.Application.Ergs;
using ErgApp.Application.HeartRate;
using ErgApp.Application.Tests.Fakes;
using ErgApp.Application.Workouts;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ErgApp.Application.Tests.Workouts;

public sealed class RunWorkoutTests
{
    private static readonly DiscoveredErg s_skiDevice = new("device-ski", "430000001");
    private static readonly DiscoveredErg s_rowDevice = new("device-row", "430000002");
    private static readonly WorkoutPlan s_skiAndRow = new(
        "Ski y remo",
        [new WorkoutSegment(MachineType.SkiErg, new DistanceTarget(Distance.FromMeters(500))), new WorkoutSegment(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(500)))],
        TransitionTiming.Included);

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 24, 17, 0, 0, TimeSpan.Zero));
    private readonly FakeErgConnector _connector = new();
    private readonly FakeCompletedWorkoutRepository _repository = new();

    [Fact]
    public async Task ExecuteAsync_RunsSavesAndReturnsTheWorkout()
    {
        await using FakeErgConnection ski = new(MachineType.SkiErg, _clock, s_skiDevice.SerialNumber);
        await using FakeErgConnection row = new(MachineType.RowErg, _clock, s_rowDevice.SerialNumber);
        ski.WillComplete(Measurement());
        row.WillComplete(Measurement(), restBefore: TimeSpan.FromSeconds(20));
        ConnectBoth(ski, row);

        CompletedWorkout workout = await Execute(CancellationToken.None);

        Assert.Same(workout, Assert.Single(_repository.Saved));
        Assert.Equal(TimeSpan.FromSeconds(20), workout.TransitionTime);
    }

    [Fact]
    public async Task ExecuteAsync_ClosesEveryConnectionWhenItFinishes()
    {
        await using FakeErgConnection ski = new(MachineType.SkiErg, _clock, s_skiDevice.SerialNumber);
        await using FakeErgConnection row = new(MachineType.RowErg, _clock, s_rowDevice.SerialNumber);
        ski.WillComplete(Measurement());
        row.WillComplete(Measurement());
        ConnectBoth(ski, row);

        await Execute(CancellationToken.None);

        Assert.True(ski.IsDisposed);
        Assert.True(row.IsDisposed);
    }

    [Fact]
    public async Task ExecuteAsync_WhenAMachineIsLost_ClosesTheConnectionsAndSavesWhatWasDoneAsIncomplete()
    {
        await using FakeErgConnection ski = new(MachineType.SkiErg, _clock, s_skiDevice.SerialNumber);
        await using FakeErgConnection row = new(MachineType.RowErg, _clock, s_rowDevice.SerialNumber);
        ski.WillComplete(Measurement());
        row.WillLoseConnection();
        ConnectBoth(ski, row);

        WorkoutInterruptedException interruption = await Assert.ThrowsAsync<WorkoutInterruptedException>(() => Execute(CancellationToken.None));

        Assert.True(ski.IsDisposed);
        CompletedWorkout saved = Assert.Single(_repository.Saved);
        Assert.Same(interruption.IncompleteWorkout, saved);
        Assert.True(saved.IsInterrupted);
        Assert.Single(saved.Results);
    }

    [Fact]
    public async Task ExecuteAsync_WhenTheFirstMachineIsLostBeforeFinishingAnything_SavesNothing()
    {
        await using FakeErgConnection ski = new(MachineType.SkiErg, _clock, s_skiDevice.SerialNumber);
        await using FakeErgConnection row = new(MachineType.RowErg, _clock, s_rowDevice.SerialNumber);
        ski.WillLoseConnection();
        ConnectBoth(ski, row);

        WorkoutInterruptedException interruption = await Assert.ThrowsAsync<WorkoutInterruptedException>(() => Execute(CancellationToken.None));

        Assert.Null(interruption.IncompleteWorkout);
        Assert.Empty(_repository.Saved);
    }

    [Fact]
    public async Task ExecuteAsync_KeepsWhatIsDoneAfterEverySegmentSoAClosedAppDoesNotLoseIt()
    {
        await using FakeErgConnection ski = new(MachineType.SkiErg, _clock, s_skiDevice.SerialNumber);
        await using FakeErgConnection row = new(MachineType.RowErg, _clock, s_rowDevice.SerialNumber);
        ski.WillComplete(Measurement());
        row.WillNeverFinish();
        ConnectBoth(ski, row);
        using CancellationTokenSource stop = new();

        Task<CompletedWorkout> running = Execute(stop.Token);
        await row.WaitingForever;

        CompletedWorkout kept = Assert.Single(_repository.Saved);
        Assert.True(kept.IsInterrupted);
        Assert.Single(kept.Results);
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
    }

    [Fact]
    public async Task ExecuteAsync_TheFinishedWorkoutReplacesWhatWasKeptAlongTheWay()
    {
        await using FakeErgConnection ski = new(MachineType.SkiErg, _clock, s_skiDevice.SerialNumber);
        await using FakeErgConnection row = new(MachineType.RowErg, _clock, s_rowDevice.SerialNumber);
        ski.WillComplete(Measurement());
        row.WillComplete(Measurement());
        ConnectBoth(ski, row);

        CompletedWorkout workout = await Execute(CancellationToken.None);

        Assert.Same(workout, Assert.Single(_repository.Saved));
        Assert.False(workout.IsInterrupted);
        Assert.Equal(3, _repository.SaveCount);
    }

    [Fact]
    public async Task ExecuteAsync_WhenCancelled_ClosesTheConnectionsAndSavesNothing()
    {
        await using FakeErgConnection ski = new(MachineType.SkiErg, _clock, s_skiDevice.SerialNumber);
        await using FakeErgConnection row = new(MachineType.RowErg, _clock, s_rowDevice.SerialNumber);
        ski.WillComplete(Measurement());
        row.WillNeverFinish();
        ConnectBoth(ski, row);
        using CancellationTokenSource cancellation = new();

        Task<CompletedWorkout> running = Execute(cancellation.Token);
        await row.WaitingForever;
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
        Assert.True(ski.IsDisposed);
        Assert.True(row.IsDisposed);
        Assert.Empty(_repository.Saved);
    }

    [Fact]
    public async Task ExecuteAsync_ReportsWhenAMachineReconnectsButNotWhenItIsClosedAtTheEnd()
    {
        await using FakeErgConnection ski = new(MachineType.SkiErg, _clock, s_skiDevice.SerialNumber);
        await using FakeErgConnection row = new(MachineType.RowErg, _clock, s_rowDevice.SerialNumber);
        ski.WillReconnectDuringNextSegment();
        ski.WillComplete(Measurement());
        row.WillComplete(Measurement());
        ConnectBoth(ski, row);
        RecordingProgress<ErgConnectionChange> changes = new();

        await Execute(CancellationToken.None, new WorkoutObservers(ConnectionChanges: changes));

        Assert.Equal(
            [
                new ErgConnectionChange(MachineType.SkiErg, s_skiDevice.SerialNumber, ErgConnectionState.Reconnecting),
                new ErgConnectionChange(MachineType.SkiErg, s_skiDevice.SerialNumber, ErgConnectionState.Connected),
            ],
            changes.Reports);
        Assert.True(ski.IsDisposed);
    }

    [Fact]
    public async Task ExecuteAsync_PassesOnTheLiveSamplesOfEveryMachine()
    {
        await using FakeErgConnection ski = new(MachineType.SkiErg, _clock, s_skiDevice.SerialNumber);
        await using FakeErgConnection row = new(MachineType.RowErg, _clock, s_rowDevice.SerialNumber);
        ErgSample skiSample = new(TimeSpan.FromSeconds(12), Distance.FromMeters(48), 30, 210, null);
        ski.WillSendSample(skiSample);
        ski.WillComplete(Measurement());
        row.WillComplete(Measurement());
        ConnectBoth(ski, row);
        RecordingProgress<ErgLiveSample> samples = new();

        await Execute(CancellationToken.None, new WorkoutObservers(LiveSamples: samples));

        Assert.Contains(new ErgLiveSample(MachineType.SkiErg, s_skiDevice.SerialNumber, skiSample), samples.Reports);
    }

    [Fact]
    public async Task ExecuteAsync_KeepsWhatEachMonitorSaid_InTheTraceOfItsSegment()
    {
        await using FakeErgConnection ski = new(MachineType.SkiErg, _clock, s_skiDevice.SerialNumber);
        await using FakeErgConnection row = new(MachineType.RowErg, _clock, s_rowDevice.SerialNumber);
        ski.WillSendSample(new ErgSample(TimeSpan.FromSeconds(12), Distance.FromMeters(48), 30, 210, 150));
        ski.WillComplete(Measurement());
        row.WillComplete(Measurement());
        ConnectBoth(ski, row);

        CompletedWorkout workout = await Execute(CancellationToken.None, new WorkoutObservers(LiveSamples: new RecordingProgress<ErgLiveSample>()));

        TracePoint point = Assert.Single(workout.Results[0].Trace!.Points);
        Assert.Equal((48, 210, 30, 150), (point.Meters, point.Watts, point.StrokeRate, point.HeartRate!.Value));
        Assert.Null(workout.Results[1].Trace);
        Assert.Equal(workout.Results[0].Trace, (await _repository.ListAsync(CancellationToken.None)).Single().Results[0].Trace);
    }

    [Fact]
    public async Task ExecuteAsync_TakesTheStrapsHeartRate_OnlyWhenTheMonitorHasNone()
    {
        await using FakeErgConnection ski = new(MachineType.SkiErg, _clock, s_skiDevice.SerialNumber);
        await using FakeErgConnection row = new(MachineType.RowErg, _clock, s_rowDevice.SerialNumber);
        ski.WillSendSample(new ErgSample(TimeSpan.FromSeconds(12), Distance.FromMeters(48), 30, 210, null));
        ski.WillComplete(Measurement());
        row.WillSendSample(new ErgSample(TimeSpan.FromSeconds(12), Distance.FromMeters(50), 28, 220, 160));
        row.WillComplete(Measurement());
        ConnectBoth(ski, row);
        await using HeartRateSource strap = new(new OneStrap(), _clock, NullLogger<HeartRateSource>.Instance);
        await strap.ConnectAsync("strap", CancellationToken.None);
        strap.Report(148);

        RecordingProgress<ErgLiveSample> live = new();

        CompletedWorkout workout = await Execute(CancellationToken.None, new WorkoutObservers(LiveSamples: live), strap);

        Assert.Equal(148, Assert.Single(workout.Results[0].Trace!.Points).HeartRate);
        Assert.Contains(live.Reports, sample => sample.Machine == MachineType.SkiErg && sample.Sample.HeartRate == 148);
        Assert.Contains(live.Reports, sample => sample.Machine == MachineType.RowErg && sample.Sample.HeartRate == 160);
    }

    private Task<CompletedWorkout> Execute(CancellationToken cancellationToken, WorkoutObservers? observers = null, HeartRateSource? strap = null)
    {
        WorkoutPreparer preparer = new(new ErgConnectionRetry(_connector, ErgConnectionRetryOptions.Default, _clock, NullLogger<ErgConnectionRetry>.Instance), NullLogger<WorkoutPreparer>.Instance);
        RunWorkout runWorkout = new(preparer, new WorkoutRunner(_clock), _repository, new RunningWorkouts(), _clock, strap);
        Dictionary<MachineType, DiscoveredErg> selection = new()
        {
            [MachineType.SkiErg] = s_skiDevice,
            [MachineType.RowErg] = s_rowDevice,
        };

        return runWorkout.ExecuteAsync(s_skiAndRow, selection, observers ?? WorkoutObservers.None, cancellationToken);
    }

    private void ConnectBoth(FakeErgConnection ski, FakeErgConnection row)
    {
        _connector.WillConnect(s_skiDevice, ski);
        _connector.WillConnect(s_rowDevice, row);
    }

    private static SegmentMeasurement Measurement()
    {
        return new SegmentMeasurement(Distance.FromMeters(500), TimeSpan.FromMinutes(2), 25, 28, 200, null);
    }

    private sealed class OneStrap : IHeartRateMonitors
    {
        public IAsyncEnumerable<HeartRateDevice> ScanAsync(CancellationToken cancellationToken) => AsyncEnumerable.Empty<HeartRateDevice>();

        public Task<IHeartRateLink> ConnectAsync(string deviceId, IProgress<int> heartRates, CancellationToken cancellationToken)
            => Task.FromResult<IHeartRateLink>(new NoLink());

        private sealed class NoLink : IHeartRateLink
        {
            public Task Lost { get; } = new TaskCompletionSource().Task;

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
