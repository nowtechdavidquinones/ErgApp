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
    private readonly WorkoutStart? _start;
    private readonly Func<CompletedWorkout, Task>? _keepSoFar;
    private readonly ManualSteps _manual;
    private CancellationTokenSource? _timeCap;

    public WorkoutRun(
        WorkoutPlan plan,
        WorkoutErgs ergs,
        TimeProvider timeProvider,
        IProgress<WorkoutProgress>? progress,
        ILogger logger,
        WorkoutStart? start = null,
        Func<CompletedWorkout, Task>? keepSoFar = null,
        ManualSteps? manual = null)
    {
        _keepSoFar = keepSoFar;
        _manual = manual ?? new ManualSteps();
        _plan = plan;
        _ergs = ergs;
        _timeProvider = timeProvider;
        _progress = progress;
        _logger = logger;
        _start = start;
        ClockStartedAt = timeProvider.GetUtcNow();
    }

    /// <summary>The same id from the first saved segment to the end, so the workout kept so far is replaced, not duplicated.</summary>
    public CompletedWorkoutId Id { get; } = CompletedWorkoutId.New();

    /// <summary>When the clock started: once the machines are ready, at the start signal, or earlier if the athlete set off first.</summary>
    public DateTimeOffset ClockStartedAt { get; private set; }

    public IReadOnlyList<SegmentResult> Results => _results;

    private DateTimeOffset LastFinishedAt => _results.Count > 0 ? _results[^1].FinishedAt : ClockStartedAt;

    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        foreach (MachineType machine in _plan.RequiredMachines)
        {
            await ProgramNextPieceAsync(machine, afterPosition: 0, cancellationToken);
        }

        Report(_plan.SegmentAt(1));
        ClockStartedAt = _start is null ? _timeProvider.GetUtcNow() : await _start.WaitAsync(cancellationToken);
        LogClockStarted(_logger, ClockStartedAt);

        using CancellationTokenSource? timeCap = _plan.Scoring.TimeCap is TimeSpan cap ? new CancellationTokenSource(TimeLeftOf(cap), _timeProvider) : null;
        _timeCap = timeCap;
        using CancellationTokenSource stopWaiting = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeCap?.Token ?? CancellationToken.None);

        for (int position = 1; _plan.SegmentAt(position) is PlannedSegment current; position++)
        {
            if (current.Segment.IsManual)
            {
                _pendingManualSegment = current;
                _pendingManualStartedAt = _restEndsAt ?? LastFinishedAt;
                _restEndsAt = null;
                if (!_plan.EndsByHand(position))
                {
                    // Starting on the next machine closes it.
                    continue;
                }

                DateTimeOffset doneAt;
                try
                {
                    doneAt = await _manual.WaitDoneAsync(_pendingManualStartedAt, stopWaiting.Token);
                }
                catch (OperationCanceledException) when (timeCap?.IsCancellationRequested == true && !cancellationToken.IsCancellationRequested)
                {
                    await StopManualAtTimeCapAsync(cancellationToken);
                    return;
                }

                CloseManual(doneAt);
                Report(_plan.SegmentAt(position + 1));
                await KeepSoFarAsync();
                continue;
            }

            MachineType machine = current.Segment.Machine!.Value;
            await FinishProgrammingAsync(machine);
            IErgConnection erg = _ergs.For(machine);
            PlannedSegment? next = _plan.SegmentAt(position + 1);
            MachineRest rest = new(this, next, current.Segment.HasRest ? current.Segment.RestAfter : TimeSpan.Zero);
            SegmentMeasurement measurement;
            erg.RestStarted += rest.OnStarted;
            try
            {
                measurement = await erg.WaitForSegmentMeasurementAsync(stopWaiting.Token);
            }
            catch (OperationCanceledException) when (timeCap?.IsCancellationRequested == true && !cancellationToken.IsCancellationRequested)
            {
                await StopAtTimeCapAsync(current, cancellationToken);
                return;
            }
            finally
            {
                erg.RestStarted -= rest.OnStarted;
            }

            bool pieceGoesOn = TakeFinished(machine);

            // A machine that counted the rest itself sends the segment when the rest is over: the work ended when the rest began,
            // and there is no rest left for the phone to count.
            DateTimeOffset? restStartedAt = rest.StartedAt;
            DateTimeOffset finishedAt = restStartedAt ?? _timeProvider.GetUtcNow();
            Record(current, measurement, finishedAt, isPartial: false);
            _restEndsAt = restStartedAt is null && next is not null && current.Segment.HasRest ? finishedAt + current.Segment.RestAfter : null;
            Report(next, _restEndsAt);
            await KeepSoFarAsync();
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
            int? repetitions = await _manual.RepetitionsAsync(_pendingManualSegment.Segment, cancellationToken);
            _results.Add(new SegmentResult(_pendingManualSegment.Segment, _pendingManualStartedAt, SegmentMeasurement.ForManualActivity(capReachedAt - _pendingManualStartedAt, repetitions), isPartial: true));
            _pendingManualSegment = null;
        }

        Report(next: null);
    }

    /// <summary>The time cap reached while the athlete was on a station they close by hand: it counts as far as they got.</summary>
    private async Task StopManualAtTimeCapAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset capReachedAt = ClockStartedAt + _plan.Scoring.TimeCap!.Value;
        if (_pendingManualSegment is not null && capReachedAt > _pendingManualStartedAt)
        {
            int? repetitions = await _manual.RepetitionsAsync(_pendingManualSegment.Segment, cancellationToken);
            _results.Add(new SegmentResult(_pendingManualSegment.Segment, _pendingManualStartedAt, SegmentMeasurement.ForManualActivity(capReachedAt - _pendingManualStartedAt, repetitions), isPartial: true));
        }

        _pendingManualSegment = null;
        Report(next: null);
    }

    /// <summary>The athlete said the station is done: its time runs from when it started to the tap, with all its repetitions.</summary>
    private void CloseManual(DateTimeOffset doneAt)
    {
        PlannedSegment station = _pendingManualSegment!;
        DateTimeOffset finishedAt = doneAt - _pendingManualStartedAt < s_shortestManualSegment ? _pendingManualStartedAt + s_shortestManualSegment : doneAt;
        int? repetitions = station.Segment.Target is RepsTarget target ? target.Repetitions : null;
        _results.Add(new SegmentResult(station.Segment, _pendingManualStartedAt, SegmentMeasurement.ForManualActivity(finishedAt - _pendingManualStartedAt, repetitions)));
        _pendingManualSegment = null;
    }

    /// <summary>Saves what is done after every segment, so a closed or crashed app does not lose it.</summary>
    private async Task KeepSoFarAsync()
    {
        if (_keepSoFar is null || _results.Count == 0)
        {
            return;
        }

        try
        {
            await _keepSoFar(new CompletedWorkout(Id, _plan, _results, ClockStartedAt, isInterrupted: true));
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LogKeepSoFarFailed(_logger, exception);
        }
    }

    private TimeSpan TimeLeftOf(TimeSpan cap)
    {
        TimeSpan left = ClockStartedAt + cap - _timeProvider.GetUtcNow();
        return left > TimeSpan.Zero ? left : TimeSpan.FromMilliseconds(1);
    }

    /// <summary>An athlete who set off before the countdown ended starts the clock with their first stroke.</summary>
    private void StartClockEarlierIfTheAthleteSetOffFirst(DateTimeOffset startedAt)
    {
        if (_results.Count > 0 || _pendingManualSegment is not null || startedAt >= ClockStartedAt)
        {
            return;
        }

        LogEarlyStart(_logger, ClockStartedAt - startedAt);
        ClockStartedAt = startedAt;
        if (_plan.Scoring.TimeCap is TimeSpan cap && _timeCap is { IsCancellationRequested: false } timeCap)
        {
            timeCap.CancelAfter(TimeLeftOf(cap));
        }
    }

    private void Record(PlannedSegment current, SegmentMeasurement measurement, DateTimeOffset finishedAt, bool isPartial)
    {
        DateTimeOffset startedAt = finishedAt - measurement.ElapsedTime;
        StartClockEarlierIfTheAthleteSetOffFirst(startedAt);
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
            [.. piece.Select((planned, index) => new ErgInterval(planned.Segment.Target, index < piece.Count - 1 ? planned.Segment.RestAfter : TimeSpan.Zero, SplitFor(planned.Segment)))],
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

    /// <summary>
    /// Splits are for a workout of a single segment, as in ErgZone: the one chosen, or an automatic one so a long piece shows
    /// splits on the monitor. In any other workout each segment is a single split.
    /// </summary>
    private SegmentTarget? SplitFor(WorkoutSegment segment)
    {
        bool isOnItsOwn = !_plan.IsAmrap && _plan.OneRound.Count == 1 && segment.Machine is not null;
        return isOnItsOwn ? segment.Split ?? ErgTargetLimits.AutomaticSplitFor(segment.Target, segment.Machine!.Value) : null;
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

    /// <summary>
    /// The rest a machine counts itself after the segment the run is waiting for: when it starts, the phone shows it at
    /// once with the next segment, instead of learning of it when the machine sends the segment at its end.
    /// </summary>
    private sealed class MachineRest(WorkoutRun run, PlannedSegment? next, TimeSpan length)
    {
        private readonly Lock _lock = new();
        private DateTimeOffset? _startedAt;

        public DateTimeOffset? StartedAt
        {
            get
            {
                lock (_lock)
                {
                    return _startedAt;
                }
            }
        }

        public void OnStarted(object? sender, EventArgs e)
        {
            DateTimeOffset now = run._timeProvider.GetUtcNow();
            lock (_lock)
            {
                if (_startedAt is not null)
                {
                    return;
                }

                _startedAt = now;
            }

            LogMachineRestStarted(run._logger, length);
            if (next is not null && length > TimeSpan.Zero)
            {
                run.Report(next, now + length);
            }
        }
    }

    private void Report(PlannedSegment? next, DateTimeOffset? restEndsAt = null)
    {
        int? totalSegments = _plan.IsAmrap ? null : _plan.OneRound.Count;
        int completedSegments = _results.Count(result => !result.IsPartial);
        _progress?.Report(new WorkoutProgress(completedSegments, totalSegments, _results.LastOrDefault(), next, restEndsAt));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The machine started a rest of {Rest} that it counts itself; the segment's work is over.")]
    private static partial void LogMachineRestStarted(ILogger logger, TimeSpan rest);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not keep the workout done so far; it goes on.")]
    private static partial void LogKeepSoFarFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Workout clock started at {StartedAt:O}.")]
    private static partial void LogClockStarted(ILogger logger, DateTimeOffset startedAt);

    [LoggerMessage(Level = LogLevel.Information, Message = "The athlete set off {Early} before the start signal; the clock starts with the first stroke.")]
    private static partial void LogEarlyStart(ILogger logger, TimeSpan early);

    [LoggerMessage(Level = LogLevel.Information, Message = "{Machine} takes {Count} segments in a row from position {Position} as one piece.")]
    private static partial void LogPieceProgrammed(ILogger logger, MachineType machine, int count, int position);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A machine could not be programmed while the workout was ending.")]
    private static partial void LogPendingProgrammingFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not release the segment still programmed on {Machine}.")]
    private static partial void LogReleaseFailed(ILogger logger, MachineType machine, Exception exception);
}
