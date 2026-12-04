using System.Runtime.CompilerServices;
using System.Threading.Channels;

using ErgApp.Application.Ergs;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

using Microsoft.Extensions.Time.Testing;

namespace ErgApp.Application.Tests.Fakes;

internal sealed class FakeErgConnection(
    MachineType machine,
    FakeTimeProvider? clock = null,
    string serialNumber = "430000001",
    List<string>? activityLog = null) : IErgConnection
{
    private readonly FakeTimeProvider _clock = clock ?? new FakeTimeProvider();
    private readonly List<string> _activityLog = activityLog ?? [];
    private readonly List<SegmentTarget> _programmedTargets = [];
    private readonly Queue<ScriptedSegment> _scriptedSegments = new();
    private readonly Queue<SegmentMeasurement?> _terminations = new();
    private readonly TaskCompletionSource _waitingForever = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Channel<ErgSample> _samples = Channel.CreateUnbounded<ErgSample>();
    private int _pendingSegments;
    private bool _reconnectDuringNextSegment;
    private bool _failToClose;

    public string SerialNumber { get; } = serialNumber;

    public MachineType Machine { get; } = machine;

    public ErgConnectionState State { get; private set; } = ErgConnectionState.Connected;

    public IReadOnlyList<SegmentTarget> ProgrammedTargets => _programmedTargets;

    public bool IsDisposed { get; private set; }

    public event EventHandler<ErgConnectionState>? StateChanged;

    public event EventHandler<ErgReadiness>? ReadinessChanged;

    public ErgReadiness Readiness { get; private set; }

    public void BecomesReady()
    {
        Readiness = ErgReadiness.Ready;
        ReadinessChanged?.Invoke(this, ErgReadiness.Ready);
    }

    public Task WaitingForever => _waitingForever.Task;

    public void WillComplete(SegmentMeasurement measurement, TimeSpan restBefore = default)
    {
        _scriptedSegments.Enqueue(new ScriptedSegment(measurement, restBefore));
    }

    /// <summary>Like a PM5 in a piece: when the work is done it starts the rest, and sends the segment when the rest is over.</summary>
    public void WillCompleteAfterItsRest(SegmentMeasurement measurement, TimeSpan rest)
    {
        _scriptedSegments.Enqueue(new ScriptedSegment(measurement, TimeSpan.Zero, RestOnTheMachine: rest));
    }

    public event EventHandler? RestStarted;

    public void WillNeverFinish()
    {
        _scriptedSegments.Enqueue(new ScriptedSegment(null, TimeSpan.Zero));
    }

    public void WillLoseConnection()
    {
        _scriptedSegments.Enqueue(new ScriptedSegment(null, TimeSpan.Zero, LosesConnection: true));
    }

    public void WhenTerminatedWillReport(SegmentMeasurement? partial)
    {
        _terminations.Enqueue(partial);
    }

    public Task<SegmentMeasurement?> TerminateSegmentAsync(CancellationToken cancellationToken)
    {
        _activityLog.Add($"{Machine} terminated");
        _pendingSegments = 0;

        return Task.FromResult(_terminations.TryDequeue(out SegmentMeasurement? partial) ? partial : null);
    }

    public void WillReconnectDuringNextSegment()
    {
        _reconnectDuringNextSegment = true;
    }

    public TaskCompletionSource? HeldReprogramming { get; private set; }

    /// <summary>From the second program on, the monitor takes its time until the test releases it.</summary>
    public void WillBeSlowToReprogram()
    {
        HeldReprogramming = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    public int MaximumSegmentsPerProgram { get; set; } = 1;

    public List<int> PieceSizes { get; } = [];

    public List<TimeSpan> ProgrammedRests { get; } = [];

    public List<SegmentTarget?> ProgrammedSplits { get; } = [];

    public Task ProgramSegmentsAsync(IReadOnlyList<ErgInterval> segments, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (segments.Count > MaximumSegmentsPerProgram)
        {
            throw new InvalidOperationException($"{Machine} takes at most {MaximumSegmentsPerProgram} segments at once.");
        }

        bool isReprogramming = _programmedTargets.Count > 0;
        _programmedTargets.AddRange(segments.Select(segment => segment.Target));
        PieceSizes.Add(segments.Count);
        ProgrammedRests.AddRange(segments.Select(segment => segment.RestAfter));
        ProgrammedSplits.AddRange(segments.Select(segment => segment.Split));
        _pendingSegments += segments.Count;
        _activityLog.Add(segments.Count == 1 ? $"{Machine} programmed" : $"{Machine} programmed {segments.Count}");
        return isReprogramming && HeldReprogramming is not null ? HeldReprogramming.Task : Task.CompletedTask;
    }

    public void WillSendSample(ErgSample sample)
    {
        _samples.Writer.TryWrite(sample);
    }

    public IAsyncEnumerable<ErgSample> ReadSamplesAsync(CancellationToken cancellationToken)
    {
        return _samples.Reader.ReadAllAsync(cancellationToken);
    }

    public async Task<SegmentMeasurement> WaitForSegmentMeasurementAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_pendingSegments == 0)
        {
            throw new InvalidOperationException($"{Machine} was asked for a result without a programmed segment.");
        }

        if (!_scriptedSegments.TryDequeue(out ScriptedSegment? scripted))
        {
            throw new InvalidOperationException($"{Machine} has no scripted segment left.");
        }

        if (scripted.LosesConnection)
        {
            ChangeState(ErgConnectionState.Disconnected);
            throw new ErgConnectionLostException(Machine, SerialNumber);
        }

        if (scripted.Measurement is null)
        {
            _waitingForever.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }

        if (_reconnectDuringNextSegment)
        {
            _reconnectDuringNextSegment = false;
            ChangeState(ErgConnectionState.Reconnecting);
            _activityLog.Add($"{Machine} reconnecting");
            ChangeState(ErgConnectionState.Connected);
        }

        _pendingSegments--;
        _clock.Advance(scripted.RestBefore + scripted.Measurement!.ElapsedTime);
        if (scripted.RestOnTheMachine > TimeSpan.Zero)
        {
            RestStarted?.Invoke(this, EventArgs.Empty);
            _clock.Advance(scripted.RestOnTheMachine);
        }

        _activityLog.Add($"{Machine} finished");
        return scripted.Measurement;
    }

    public bool HasLeft { get; private set; }

    public Task LeaveAsync(CancellationToken cancellationToken)
    {
        HasLeft = true;
        _activityLog.Add($"{Machine} left");
        return Task.CompletedTask;
    }

    public int DisposeCount { get; private set; }

    public void WillFailToClose()
    {
        _failToClose = true;
    }

    public ValueTask DisposeAsync()
    {
        DisposeCount++;
        if (_failToClose)
        {
            throw new IOException($"{Machine} could not be closed.");
        }

        IsDisposed = true;
        ChangeState(ErgConnectionState.Disconnected);
        return ValueTask.CompletedTask;
    }

    private void ChangeState(ErgConnectionState state)
    {
        State = state;
        StateChanged?.Invoke(this, state);
    }

    private sealed record ScriptedSegment(SegmentMeasurement? Measurement, TimeSpan RestBefore, bool LosesConnection = false, TimeSpan RestOnTheMachine = default);
}
