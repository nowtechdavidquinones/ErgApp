using ErgApp.Application.Ergs;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

using Microsoft.Extensions.Logging;

namespace ErgApp.Application.Workouts;

internal sealed partial class WorkoutRun
{
    private static readonly TimeSpan s_shortestManualSegment = TimeSpan.FromMilliseconds(10);

    private readonly WorkoutPlan _plan;
    private readonly WorkoutErgs _ergs;
    private readonly TimeProvider _timeProvider;
    private readonly IProgress<WorkoutProgress>? _progress;
    private readonly ILogger _logger;
    private readonly Dictionary<MachineType, PlannedSegment> _programmedSegments = [];
    private readonly Dictionary<MachineType, Task> _programming = [];
    private readonly Lock _programmedLock = new();
    private readonly List<SegmentResult> _results = [];
    private PlannedSegment? _pendingManualSegment;
    private DateTimeOffset _pendingManualStartedAt;

    public WorkoutRun(WorkoutPlan plan, WorkoutErgs ergs, TimeProvider timeProvider, IProgress<WorkoutProgress>? progress, ILogger logger)
    {
        _plan = plan;
        _ergs = ergs;
        _timeProvider = timeProvider;
        _progress = progress;
        _logger = logger;
        ClockStartedAt = timeProvider.GetUtcNow();
    }

    public DateTimeOffset ClockStartedAt { get; }

    public IReadOnlyList<SegmentResult> Results => _results;

    private DateTimeOffset LastFinishedAt => _results.Count > 0 ? _results[^1].FinishedAt : ClockStartedAt;

    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        foreach (MachineType machine in _plan.RequiredMachines)
        {
            await ProgramNextSegmentAsync(machine, afterPosition: 0, cancellationToken);
        }

        Report(_plan.SegmentAt(1));

        using CancellationTokenSource? timeCap = _plan.Scoring.TimeCap is TimeSpan cap ? new CancellationTokenSource(cap, _timeProvider) : null;
        using CancellationTokenSource stopWaiting = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeCap?.Token ?? CancellationToken.None);

        for (int position = 1; _plan.SegmentAt(position) is PlannedSegment current; position++)
        {
            if (current.Segment.IsManual)
            {
                _pendingManualSegment = current;
                _pendingManualStartedAt = LastFinishedAt;
                continue;
            }

            MachineType machine = current.Segment.Machine!.Value;
            await FinishProgrammingAsync(machine);
            SegmentMeasurement measurement;
            try
            {
                measurement = await _ergs.For(machine).WaitForSegmentMeasurementAsync(stopWaiting.Token);
            }
            catch (OperationCanceledException) when (timeCap?.IsCancellationRequested == true && !cancellationToken.IsCancellationRequested)
            {
                await StopAtTimeCapAsync(current, cancellationToken);
                return;
            }

            ForgetProgrammed(machine);
            Record(current, measurement, _timeProvider.GetUtcNow(), isPartial: false);
            Report(_plan.SegmentAt(position + 1));

            // The athlete is already on the next machine, which was programmed earlier; this one is reprogrammed meanwhile.
            lock (_programmedLock)
            {
                _programming[machine] = ProgramNextSegmentAsync(machine, current.Position, cancellationToken);
            }
        }

        await FinishAllProgrammingAsync();
    }

    public async Task ReleaseProgrammedErgsAsync()
    {
        try
        {
            await FinishAllProgrammingAsync();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LogPendingProgrammingFailed(_logger, exception);
        }

        List<MachineType> programmed;
        lock (_programmedLock)
        {
            programmed = [.. _programmedSegments.Keys];
        }

        foreach (MachineType machine in programmed)
        {
            try
            {
                await _ergs.For(machine).TerminateSegmentAsync(CancellationToken.None);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                LogReleaseFailed(_logger, machine, exception);
            }
        }

        lock (_programmedLock)
        {
            _programmedSegments.Clear();
        }
    }

    private async Task StopAtTimeCapAsync(PlannedSegment current, CancellationToken cancellationToken)
    {
        MachineType machine = current.Segment.Machine!.Value;
        DateTimeOffset capReachedAt = ClockStartedAt + _plan.Scoring.TimeCap!.Value;
        SegmentMeasurement? partial = await _ergs.For(machine).TerminateSegmentAsync(cancellationToken);
        ForgetProgrammed(machine);

        if (partial is not null)
        {
            Record(current, partial, capReachedAt, isPartial: true);
        }
        else if (_pendingManualSegment is not null && capReachedAt > _pendingManualStartedAt)
        {
            _results.Add(new SegmentResult(_pendingManualSegment.Segment, _pendingManualStartedAt, SegmentMeasurement.ForManualActivity(capReachedAt - _pendingManualStartedAt), isPartial: true));
            _pendingManualSegment = null;
        }

        Report(next: null);
    }

    private void Record(PlannedSegment current, SegmentMeasurement measurement, DateTimeOffset finishedAt, bool isPartial)
    {
        DateTimeOffset startedAt = finishedAt - measurement.ElapsedTime;
        if (_pendingManualSegment is not null)
        {
            if (startedAt - _pendingManualStartedAt < s_shortestManualSegment)
            {
                startedAt = _pendingManualStartedAt + s_shortestManualSegment;
            }

            _results.Add(new SegmentResult(_pendingManualSegment.Segment, _pendingManualStartedAt, SegmentMeasurement.ForManualActivity(startedAt - _pendingManualStartedAt)));
            _pendingManualSegment = null;
        }
        else if (startedAt < LastFinishedAt)
        {
            startedAt = LastFinishedAt;
        }

        _results.Add(new SegmentResult(current.Segment, startedAt, measurement, isPartial));
    }

    private async Task ProgramNextSegmentAsync(MachineType machine, int afterPosition, CancellationToken cancellationToken)
    {
        PlannedSegment? next = NextSegmentFor(machine, afterPosition);
        if (next is null)
        {
            return;
        }

        await _ergs.For(machine).ProgramSegmentAsync(next.Segment.Target, cancellationToken);
        lock (_programmedLock)
        {
            _programmedSegments[machine] = next;
        }
    }

    private async Task FinishProgrammingAsync(MachineType machine)
    {
        Task? programming;
        lock (_programmedLock)
        {
            _programming.Remove(machine, out programming);
        }

        if (programming is not null)
        {
            await programming;
        }
    }

    private async Task FinishAllProgrammingAsync()
    {
        Task[] programming;
        lock (_programmedLock)
        {
            programming = [.. _programming.Values];
            _programming.Clear();
        }

        await Task.WhenAll(programming);
    }

    private void ForgetProgrammed(MachineType machine)
    {
        lock (_programmedLock)
        {
            _programmedSegments.Remove(machine);
        }
    }

    private PlannedSegment? NextSegmentFor(MachineType machine, int afterPosition)
    {
        int lastPositionToCheck = afterPosition + _plan.OneRound.Count;
        for (int position = afterPosition + 1; position <= lastPositionToCheck; position++)
        {
            PlannedSegment? planned = _plan.SegmentAt(position);
            if (planned is null)
            {
                return null;
            }

            if (planned.Segment.Machine == machine)
            {
                return planned;
            }
        }

        return null;
    }

    private void Report(PlannedSegment? next)
    {
        int? totalSegments = _plan.IsAmrap ? null : _plan.OneRound.Count;
        int completedSegments = _results.Count(result => !result.IsPartial);
        _progress?.Report(new WorkoutProgress(completedSegments, totalSegments, _results.LastOrDefault(), next));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A machine could not be programmed while the workout was ending.")]
    private static partial void LogPendingProgrammingFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not release the segment still programmed on {Machine}.")]
    private static partial void LogReleaseFailed(ILogger logger, MachineType machine, Exception exception);
}
