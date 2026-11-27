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
    private readonly Dictionary<MachineType, Queue<PlannedSegment>> _programmedSegments = [];
    private readonly Dictionary<MachineType, Task> _programming = [];
    private readonly Lock _programmedLock = new();
    private readonly List<SegmentResult> _results = [];
    private PlannedSegment? _pendingManualSegment;
    private DateTimeOffset _pendingManualStartedAt;
    private DateTimeOffset? _restEndsAt;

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
            await ProgramNextPieceAsync(machine, afterPosition: 0, cancellationToken);
        }

        Report(_plan.SegmentAt(1));

        using CancellationTokenSource? timeCap = _plan.Scoring.TimeCap is TimeSpan cap ? new CancellationTokenSource(cap, _timeProvider) : null;
        using CancellationTokenSource stopWaiting = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeCap?.Token ?? CancellationToken.None);

        for (int position = 1; _plan.SegmentAt(position) is PlannedSegment current; position++)
        {
            if (current.Segment.IsManual)
            {
                _pendingManualSegment = current;
                _pendingManualStartedAt = _restEndsAt ?? LastFinishedAt;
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

            bool pieceGoesOn = TakeFinished(machine);
            DateTimeOffset finishedAt = _timeProvider.GetUtcNow();
            Record(current, measurement, finishedAt, isPartial: false);
            PlannedSegment? next = _plan.SegmentAt(position + 1);
            _restEndsAt = next is not null && current.Segment.HasRest ? finishedAt + current.Segment.RestAfter : null;
            Report(next, _restEndsAt);
            if (pieceGoesOn)
            {
                // The machine already has the next segment: it goes on to it by itself, with no stop.
                continue;
            }

            // The athlete is already on the next machine, which was programmed earlier; this one is reprogrammed meanwhile.
            lock (_programmedLock)
            {
                _programming[machine] = ProgramNextPieceAsync(machine, current.Position, cancellationToken);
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

    private async Task ProgramNextPieceAsync(MachineType machine, int afterPosition, CancellationToken cancellationToken)
    {
        IErgConnection erg = _ergs.For(machine);
        List<PlannedSegment> piece = NextPieceFor(machine, afterPosition, erg.MaximumSegmentsPerProgram);
        if (piece.Count == 0)
        {
            return;
        }

        // Inside the piece the monitor counts the rests; after its last segment the phone does, as the athlete moves on.
        await erg.ProgramSegmentsAsync(
            [.. piece.Select((planned, index) => new ErgInterval(planned.Segment.Target, index < piece.Count - 1 ? planned.Segment.RestAfter : TimeSpan.Zero))],
            cancellationToken);
        lock (_programmedLock)
        {
            _programmedSegments[machine] = new Queue<PlannedSegment>(piece);
        }

        if (piece.Count > 1)
        {
            LogPieceProgrammed(_logger, machine, piece.Count, piece[0].Position);
        }
    }

    /// <summary>Marks the machine's current segment as done; true when the machine already has the next one of its piece.</summary>
    private bool TakeFinished(MachineType machine)
    {
        lock (_programmedLock)
        {
            if (!_programmedSegments.TryGetValue(machine, out Queue<PlannedSegment>? piece))
            {
                return false;
            }

            piece.TryDequeue(out _);
            if (piece.Count > 0)
            {
                return true;
            }

            _programmedSegments.Remove(machine);
            return false;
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

    /// <summary>
    /// The machine's next segment and the ones that follow it straight away on the same machine, with nothing in between:
    /// they go to the machine together so the athlete never has to stop between them. An AMRAP on a single machine has no end,
    /// so it goes in batches of what the machine takes.
    /// </summary>
    private List<PlannedSegment> NextPieceFor(MachineType machine, int afterPosition, int maximumSegments)
    {
        List<PlannedSegment> piece = [];
        if (NextSegmentFor(machine, afterPosition) is not PlannedSegment first)
        {
            return piece;
        }

        piece.Add(first);
        for (int position = first.Position + 1; piece.Count < maximumSegments; position++)
        {
            if (_plan.SegmentAt(position) is not PlannedSegment following || following.Segment.Machine != machine)
            {
                break;
            }

            piece.Add(following);
        }

        return piece;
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

    private void Report(PlannedSegment? next, DateTimeOffset? restEndsAt = null)
    {
        int? totalSegments = _plan.IsAmrap ? null : _plan.OneRound.Count;
        int completedSegments = _results.Count(result => !result.IsPartial);
        _progress?.Report(new WorkoutProgress(completedSegments, totalSegments, _results.LastOrDefault(), next, restEndsAt));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "{Machine} takes {Count} segments in a row from position {Position} as one piece.")]
    private static partial void LogPieceProgrammed(ILogger logger, MachineType machine, int count, int position);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A machine could not be programmed while the workout was ending.")]
    private static partial void LogPendingProgrammingFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not release the segment still programmed on {Machine}.")]
    private static partial void LogReleaseFailed(ILogger logger, MachineType machine, Exception exception);
}
