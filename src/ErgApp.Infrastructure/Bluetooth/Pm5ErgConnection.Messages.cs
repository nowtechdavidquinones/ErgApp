using ErgApp.Application.Ergs;
using ErgApp.Concept2.Bluetooth;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;

using Plugin.BLE.Abstractions.EventArgs;

namespace ErgApp.Infrastructure.Bluetooth;

/// <summary>What the PM5 sends: status, stroke, split and summary messages turned into live samples and segment measurements.</summary>
public sealed partial class Pm5ErgConnection : IErgConnection
{
    private void OnValueUpdated(object? sender, CharacteristicUpdatedEventArgs args)
    {
        try
        {
            byte[] payload = args.Characteristic.Value ?? [];
            LogMessageReceived(_logger, SerialNumber, new Pm5CharacteristicName(args.Characteristic.Id), new Pm5Bytes(payload));
            HandleMessage(args.Characteristic.Id, payload);
        }
        catch (Pm5ProtocolException exception)
        {
            LogMalformedMessage(_logger, args.Characteristic.Id, SerialNumber, exception);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // A message the PM5 sends must never close the app: it is noted and the next messages go on.
            LogUnusableMessage(_logger, args.Characteristic.Id, SerialNumber, exception);
        }
    }

    private void HandleMessage(Guid characteristicId, byte[] payload)
    {
        lock (_messagesLock)
        {
            if (characteristicId == Pm5Uuids.ControlTransmit)
            {
                _control.OnTransmitted(payload);
                return;
            }

            if (characteristicId == Pm5Uuids.EndOfWorkoutSummary)
            {
                HandleSummary(Pm5EndOfWorkoutSummary.Parse(payload));
                return;
            }

            if (characteristicId == Pm5Uuids.SplitIntervalData)
            {
                Pm5SplitIntervalData split = Pm5SplitIntervalData.Parse(payload);
                if (_hasSegmentInProgress && !_intervals.IsFollowing)
                {
                    _details.OnSplit(split);
                }

                DeliverIntervals(_intervals.OnSplit(split, Latest()));
                return;
            }

            if (characteristicId == Pm5Uuids.AdditionalSplitIntervalData)
            {
                Pm5AdditionalSplitIntervalData additionalSplit = Pm5AdditionalSplitIntervalData.Parse(payload);
                if (_hasSegmentInProgress && !_intervals.IsFollowing)
                {
                    _details.OnAdditionalSplit(additionalSplit);
                }

                DeliverIntervals(_intervals.OnAdditionalSplit(additionalSplit, Latest()));
                return;
            }

            if (characteristicId == Pm5Uuids.AdditionalStatus2)
            {
                _latestAdditionalStatus2 = Pm5AdditionalStatus2.Parse(payload);
                _measurementBuilder.Apply(_latestAdditionalStatus2);
                if (_sampleBuilder.Apply(_latestAdditionalStatus2) is ErgSample withCalories && _intervals.InCurrentInterval(withCalories) is ErgSample shownWithCalories)
                {
                    Show(shownWithCalories);
                }

                return;
            }

            ErgSample? sample = BuildSample(characteristicId, payload);
            if (sample is not null && _intervals.InCurrentInterval(sample) is ErgSample shown)
            {
                Show(shown);
            }
        }
    }

    private void HandleSummary(Pm5EndOfWorkoutSummary summary)
    {
        // A minute after a workout the PM5 sends its summary again with the recovery heart rate; same workout, same numbers.
        bool isRepeated = _lastSummary is not null
            && summary.LogEntry == _lastSummary.LogEntry
            && summary.ElapsedTime == _lastSummary.ElapsedTime
            && summary.DistanceMeters.Equals(_lastSummary.DistanceMeters);
        _lastSummary = summary;
        if (!_hasSegmentInProgress || isRepeated)
        {
            LogSummaryIgnored(_logger, SerialNumber);
            return;
        }

        if (_intervals.IsFollowing)
        {
            DeliverIntervals(_intervals.OnWorkoutEnd(summary, Latest()));
            return;
        }

        FinishPiece();
        _measurements.Writer.TryWrite(_details.Complete(_measurementBuilder.Complete(summary), summary));
    }

    private void DeliverIntervals(IReadOnlyList<SegmentMeasurement> closed)
    {
        foreach (SegmentMeasurement measurement in closed)
        {
            _measurements.Writer.TryWrite(_details.Complete(measurement));
        }

        if (closed.Count > 0)
        {
            LogIntervalsClosed(_logger, SerialNumber, closed.Count, _intervals.Remaining);
        }

        if (closed.Count > 0 && !_intervals.IsFollowing)
        {
            FinishPiece();
        }
    }

    private void FinishPiece()
    {
        _hasSegmentInProgress = false;
        _closesOnFinishedStatus = false;
        _programmed = null;
        _intervals.Stop();
        ForgetReadiness(ErgReadiness.Idle);
    }

    /// <summary>Closes what is left of a workout the PM5 ended while the link was down; true when something was closed.</summary>
    private bool CloseFinishedWorkout()
    {
        if (_intervals.IsFollowing)
        {
            DeliverIntervals(_intervals.OnWorkoutEnd(summary: null, Latest()));
            return true;
        }

        if (MeasureSegmentSoFar() is not SegmentMeasurement finished)
        {
            return false;
        }

        _hasSegmentInProgress = false;
        _closesOnFinishedStatus = false;
        _measurements.Writer.TryWrite(_details.Complete(finished));
        return true;
    }

    private void Show(ErgSample sample)
    {
        if (_hasSegmentInProgress)
        {
            _details.Observe(sample);
        }

        _samples.Writer.TryWrite(sample);
    }

    private Pm5Latest Latest() => new(_latestGeneralStatus, _latestAdditionalStatus, _latestAdditionalStatus2);

    private ErgSample? BuildSample(Guid characteristicId, byte[] payload)
    {
        if (characteristicId == Pm5Uuids.GeneralStatus)
        {
            _latestGeneralStatus = Pm5GeneralStatus.Parse(payload);
            if (_intervals.OnGeneralStatus(_latestGeneralStatus, _latestAdditionalStatus2) && _hasSegmentInProgress)
            {
                LogRestStarted(_logger, SerialNumber, _intervals.Remaining);
                RestStarted?.Invoke(this, EventArgs.Empty);
            }

            ReleaseStatusWaiters(_latestGeneralStatus);
            NoticeDroppedWorkout(_latestGeneralStatus);
            CloseSegmentFinishedWhileDisconnected();
            return _sampleBuilder.Apply(_latestGeneralStatus);
        }

        if (characteristicId == Pm5Uuids.AdditionalStatus)
        {
            _latestAdditionalStatus = Pm5AdditionalStatus.Parse(payload);
            return _sampleBuilder.Apply(_latestAdditionalStatus);
        }

        if (characteristicId == Pm5Uuids.AdditionalStrokeData)
        {
            return _sampleBuilder.Apply(Pm5AdditionalStrokeData.Parse(payload));
        }

        if (characteristicId == Pm5Uuids.StrokeData)
        {
            return _sampleBuilder.Apply(Pm5StrokeData.Parse(payload));
        }

        if (characteristicId == Pm5Uuids.ForceCurveData)
        {
            return _forceCurves.Add(Pm5ForceCurvePacket.Parse(payload)) is IReadOnlyList<int> curve ? _sampleBuilder.Apply(curve) : null;
        }

        return null;
    }

    private SegmentMeasurement? MeasureSegmentSoFar()
    {
        if (_intervals.IsFollowing)
        {
            return _latestGeneralStatus is { WorkoutState: not Pm5WorkoutState.WaitToBegin } ? _intervals.CurrentIntervalSoFar(Latest()) : null;
        }

        if (_latestGeneralStatus is null
            || _latestGeneralStatus.WorkoutState == Pm5WorkoutState.WaitToBegin
            || _latestGeneralStatus.ElapsedTime <= TimeSpan.Zero)
        {
            return null;
        }

        return new SegmentMeasurement(
            Distance.FromMeters((int)Math.Floor(_latestGeneralStatus.DistanceMeters)),
            _latestGeneralStatus.ElapsedTime,
            _latestAdditionalStatus2?.TotalCalories ?? 0,
            _latestAdditionalStatus?.StrokeRate ?? 0,
            _latestAdditionalStatus2?.AveragePowerWatts ?? 0,
            _latestAdditionalStatus?.HeartRate);
    }
}
