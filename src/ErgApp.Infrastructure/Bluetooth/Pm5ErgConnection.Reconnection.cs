using ErgApp.Application.Ergs;
using ErgApp.Concept2.Bluetooth;

using Plugin.BLE.Abstractions.EventArgs;

namespace ErgApp.Infrastructure.Bluetooth;

/// <summary>A lost Bluetooth link: reconnecting, picking the segment in progress back up, and giving up when it cannot.</summary>
public sealed partial class Pm5ErgConnection : IErgConnection
{
    private void OnDeviceConnectionLost(object? sender, DeviceErrorEventArgs args)
    {
        if (args.Device?.Id != _device.Id)
        {
            return;
        }

        Pm5Characteristics lost;
        lock (_stateLock)
        {
            if (Volatile.Read(ref _isDisposed) == 1 || _state != ErgConnectionState.Connected)
            {
                return;
            }

            _state = ErgConnectionState.Reconnecting;
            _connected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            lost = _characteristics;
        }

        LogConnectionLost(_logger, SerialNumber);
        Unsubscribe(lost);
        StateChanged?.Invoke(this, ErgConnectionState.Reconnecting);
        lock (_stateLock)
        {
            if (Volatile.Read(ref _isDisposed) == 0)
            {
                CancellationToken lifetime = _lifetime.Token;
                _reconnecting = Task.Run(() => ReconnectAsync(lifetime), CancellationToken.None);
            }
        }
    }

    private async Task ReconnectAsync(CancellationToken lifetime)
    {
        Pm5ReconnectionOptions options = _reconnection.Options;
        for (int attempt = 1; attempt <= options.MaxAttempts || HasSegmentInProgress(); attempt++)
        {
            try
            {
                if (attempt > 1)
                {
                    await Task.Delay(options.DelayBetweenAttempts, _reconnection.TimeProvider, lifetime);
                }

                using CancellationTokenSource attemptTimeout = new(options.AttemptTimeout, _reconnection.TimeProvider);
                using CancellationTokenSource attemptToken = CancellationTokenSource.CreateLinkedTokenSource(lifetime, attemptTimeout.Token);
                await ReconnectOnceAsync(attemptToken.Token);
                LogReconnected(_logger, SerialNumber, attempt);
                StateChanged?.Invoke(this, ErgConnectionState.Connected);
                return;
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                LogReconnectionAttemptFailed(_logger, SerialNumber, attempt, options.MaxAttempts, exception);
            }
        }

        GiveUp();
    }

    private async Task ReconnectOnceAsync(CancellationToken cancellationToken)
    {
        Pm5Characteristics characteristics = await _reconnection.ReconnectAsync(cancellationToken);
        try
        {
            await SubscribeAsync(characteristics, cancellationToken);
            await RecoverSegmentAsync(characteristics, cancellationToken);
            lock (_stateLock)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _characteristics = characteristics;
                _state = ErgConnectionState.Connected;
                _connected.TrySetResult();
            }
        }
        catch
        {
            Unsubscribe(characteristics);
            throw;
        }
    }

    private async Task RecoverSegmentAsync(Pm5Characteristics characteristics, CancellationToken cancellationToken)
    {
        lock (_messagesLock)
        {
            if (!_hasSegmentInProgress)
            {
                return;
            }
        }

        if (!characteristics.AdditionalStatus2.CanRead || !characteristics.AdditionalStatus.CanRead || !characteristics.GeneralStatus.CanRead)
        {
            lock (_messagesLock)
            {
                _closesOnFinishedStatus = true;
            }

            LogCannotRecoverByReading(_logger, SerialNumber);
            return;
        }

        (byte[] additionalStatus2, _) = await characteristics.AdditionalStatus2.ReadAsync(cancellationToken);
        (byte[] additionalStatus, _) = await characteristics.AdditionalStatus.ReadAsync(cancellationToken);
        (byte[] generalStatus, _) = await characteristics.GeneralStatus.ReadAsync(cancellationToken);
        Pm5AdditionalStatus2 latestAdditionalStatus2 = Pm5AdditionalStatus2.Parse(additionalStatus2);
        Pm5AdditionalStatus latestAdditionalStatus = Pm5AdditionalStatus.Parse(additionalStatus);
        Pm5GeneralStatus latestGeneralStatus = Pm5GeneralStatus.Parse(generalStatus);

        lock (_messagesLock)
        {
            _latestAdditionalStatus2 = latestAdditionalStatus2;
            _measurementBuilder.Apply(latestAdditionalStatus2);
            _latestAdditionalStatus = latestAdditionalStatus;
            _latestGeneralStatus = latestGeneralStatus;
            if (!_hasSegmentInProgress || !HasFinished(latestGeneralStatus.WorkoutState) || !CloseFinishedWorkout())
            {
                return;
            }
        }

        LogSegmentFinishedWhileDisconnected(_logger, SerialNumber);
    }

    private static bool HasFinished(Pm5WorkoutState workoutState)
    {
        return workoutState is Pm5WorkoutState.WorkoutEnd or Pm5WorkoutState.Terminate or Pm5WorkoutState.WorkoutLogged;
    }

    private void GiveUp()
    {
        LogReconnectionAbandoned(_logger, SerialNumber);
        ErgConnectionLostException connectionLost = new(Machine, SerialNumber);

        // Disconnected first: whoever reads the samples' end must already see the connection as lost.
        EndConnection(connectionLost);
        _samples.Writer.TryComplete(connectionLost);
        _measurements.Writer.TryComplete(connectionLost);
    }

    private void EndConnection(Exception reason)
    {
        lock (_stateLock)
        {
            _state = ErgConnectionState.Disconnected;
            if (_connected.TrySetException(reason))
            {
                _ = _connected.Task.Exception;
            }
        }

        StateChanged?.Invoke(this, ErgConnectionState.Disconnected);
    }

    private void CloseSegmentFinishedWhileDisconnected()
    {
        if (!_closesOnFinishedStatus || !_hasSegmentInProgress || !HasFinished(_latestGeneralStatus!.WorkoutState) || !CloseFinishedWorkout())
        {
            return;
        }

        LogSegmentFinishedWhileDisconnected(_logger, SerialNumber);
    }
}
