using ErgApp.Application.Ergs;
using ErgApp.Concept2.Bluetooth;
using ErgApp.Concept2.Csafe;

namespace ErgApp.Infrastructure.Bluetooth;

/// <summary>Programming the PM5: getting it ready, checking it took the workout, its readiness, and programming it again when it drops the workout.</summary>
public sealed partial class Pm5ErgConnection : IErgConnection
{
    /// <summary>
    /// While a segment is programmed or running the PM5 keeps counting on its own, so the link is retried until it comes back
    /// or the workout is cancelled; without a segment the attempts are limited.
    /// </summary>
    private bool HasSegmentInProgress()
    {
        lock (_messagesLock)
        {
            return _hasSegmentInProgress;
        }
    }

    /// <summary>Writes the program and checks on the status that the PM5 took it; once taken, it is ready after the settle time.</summary>
    private async Task<bool> ProgramAndConfirmAsync(Pm5SegmentProgram program, IReadOnlyList<ErgInterval> segments, bool canCheck, CancellationToken cancellationToken)
    {
        Pm5WorkoutType expectedType = program.ExpectedType;
        for (int attempt = 1; attempt <= ProgrammingAttempts; attempt++)
        {
            LogProgramming(_logger, SerialNumber, expectedType, segments.Count);
            foreach (byte[] frame in program.Frames)
            {
                await WriteControlAsync(frame, cancellationToken);
            }

            lock (_messagesLock)
            {
                _hasSegmentInProgress = true;
                _closesOnFinishedStatus = false;
                _details.Reset();
                if (program.IsVariableInterval)
                {
                    _intervals.Follow(segments);
                }
                else
                {
                    _intervals.Stop();
                }
            }

            if (!canCheck || await WaitForStatusAsync(status => status.WorkoutType == expectedType, _programming.AcceptTimeout, cancellationToken))
            {
                LogSegmentAccepted(_logger, SerialNumber, expectedType);
                BecomeReadyAfterSettling();
                return true;
            }

            LogSegmentNotAccepted(_logger, SerialNumber, LatestGeneralStatus()?.WorkoutType, attempt);
            await EndCurrentWorkoutAsync(cancellationToken);
        }

        return false;
    }

    private void BecomeReadyAfterSettling()
    {
        int generation = ForgetReadiness(ErgReadiness.Preparing);
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(_programming.SettleTime, TimeProvider.System, _lifetime.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            if (Volatile.Read(ref _readinessGeneration) == generation && HasSegmentInProgress())
            {
                ChangeReadiness(ErgReadiness.Ready);
            }
        });
    }

    /// <summary>Moves to a new readiness and invalidates any pending «ready» from an earlier program.</summary>
    private int ForgetReadiness(ErgReadiness readiness)
    {
        int generation = Interlocked.Increment(ref _readinessGeneration);
        ChangeReadiness(readiness);
        return generation;
    }

    private void ChangeReadiness(ErgReadiness readiness)
    {
        if ((ErgReadiness)Interlocked.Exchange(ref _readiness, (int)readiness) != readiness)
        {
            ReadinessChanged?.Invoke(this, readiness);
        }
    }

    /// <summary>The PM5 went back to Just Row with our piece pending (the athlete started before it was set up): stop, then program it again.</summary>
    private void NoticeDroppedWorkout(Pm5GeneralStatus status)
    {
        if (!_hasSegmentInProgress
            || _programmed is null
            || Volatile.Read(ref _commanding) > 0
            || status.WorkoutType is not (Pm5WorkoutType.JustRowNoSplits or Pm5WorkoutType.JustRowSplits)
            || Interlocked.CompareExchange(ref _isRecovering, 1, 0) != 0)
        {
            return;
        }

        LogWorkoutDropped(_logger, SerialNumber, status.WorkoutType);
        _ = Task.Run(RecoverDroppedWorkoutAsync);
    }

    private async Task RecoverDroppedWorkoutAsync()
    {
        CancellationToken lifetime = _lifetime.Token;
        Interlocked.Increment(ref _commanding);
        try
        {
            ForgetReadiness(ErgReadiness.StopToReprogram);
            bool tried = false;
            while (HasSegmentInProgress())
            {
                if (tried)
                {
                    // The monitor did not take it: it is probably on a screen of its own, such as the calibration.
                    // Every command would interrupt that screen, so nothing is sent until the athlete is done there
                    // and moves the machine again; then it is programmed once the machine stops.
                    ForgetReadiness(ErgReadiness.FinishOnMonitor);
                    LogWaitingForMonitor(_logger, SerialNumber);
                    await WaitForStatusAsync(status => status.RowingState != Pm5RowingState.Inactive, Timeout.InfiniteTimeSpan, lifetime);
                    ForgetReadiness(ErgReadiness.StopToReprogram);
                }

                await WaitForStatusAsync(status => status.RowingState == Pm5RowingState.Inactive, Timeout.InfiniteTimeSpan, lifetime);
                tried = true;
                (Pm5SegmentProgram Program, IReadOnlyList<ErgInterval> Segments)? programmed;
                lock (_messagesLock)
                {
                    programmed = _hasSegmentInProgress ? _programmed : null;
                }

                if (programmed is not (Pm5SegmentProgram program, IReadOnlyList<ErgInterval> segments))
                {
                    return;
                }

                ForgetReadiness(ErgReadiness.Preparing);
                await GetMonitorReadyAsync(waitForStillFlywheel: false, lifetime);
                if (await ProgramAndConfirmAsync(program, segments, canCheck: true, lifetime))
                {
                    LogWorkoutReprogrammed(_logger, SerialNumber);
                    return;
                }

                ForgetReadiness(ErgReadiness.StopToReprogram);
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LogReprogrammingFailed(_logger, SerialNumber, exception);
        }
        finally
        {
            Interlocked.Decrement(ref _commanding);
            Volatile.Write(ref _isRecovering, 0);
        }
    }

    private Pm5GeneralStatus? LatestGeneralStatus()
    {
        lock (_messagesLock)
        {
            return _latestGeneralStatus;
        }
    }

    /// <summary>Like Concept2's own state transitions: a finished workout needs a terminate, and a spinning flywheel must stop before a workout is programmed.</summary>
    private async Task GetMonitorReadyAsync(bool waitForStillFlywheel, CancellationToken cancellationToken)
    {
        Pm5GeneralStatus status = LatestGeneralStatus()!;
        if (status.WorkoutState != Pm5WorkoutState.WaitToBegin)
        {
            LogEndingPreviousWorkout(_logger, SerialNumber, status.WorkoutState);
            await EndCurrentWorkoutAsync(cancellationToken);
        }

        if (waitForStillFlywheel && !await WaitForStatusAsync(IsIdle, _programming.IdleTimeout, cancellationToken))
        {
            LogMonitorNotIdle(_logger, SerialNumber, LatestGeneralStatus()?.RowingState, LatestGeneralStatus()?.WorkoutState);
        }
    }

    private async Task EndCurrentWorkoutAsync(CancellationToken cancellationToken)
    {
        await WriteControlAsync(Pm5WorkoutProgram.Terminate(), cancellationToken);
        await Task.Delay(s_screenChangeTime, TimeProvider.System, cancellationToken);
    }

    private static bool IsIdle(Pm5GeneralStatus status) => status.RowingState == Pm5RowingState.Inactive && status.WorkoutState == Pm5WorkoutState.WaitToBegin;

    private async Task<bool> WaitForStatusAsync(Func<Pm5GeneralStatus, bool> condition, TimeSpan timeout, CancellationToken cancellationToken)
    {
        TaskCompletionSource matched = new(TaskCreationOptions.RunContinuationsAsynchronously);
        (Func<Pm5GeneralStatus, bool> Condition, TaskCompletionSource Matched) waiter = (condition, matched);
        lock (_messagesLock)
        {
            if (_latestGeneralStatus is not null && condition(_latestGeneralStatus))
            {
                return true;
            }

            _statusWaiters.Add(waiter);
        }

        try
        {
            await matched.Task.WaitAsync(timeout, TimeProvider.System, cancellationToken);
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
        finally
        {
            lock (_messagesLock)
            {
                _statusWaiters.Remove(waiter);
            }
        }
    }

    private void ReleaseStatusWaiters(Pm5GeneralStatus status)
    {
        foreach ((Func<Pm5GeneralStatus, bool> condition, TaskCompletionSource matched) in _statusWaiters)
        {
            if (condition(status))
            {
                matched.TrySetResult();
            }
        }
    }
}
