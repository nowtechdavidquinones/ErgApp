using ErgApp.Application.Ergs;
using ErgApp.Concept2.Bluetooth;

using Microsoft.Extensions.Logging;

namespace ErgApp.Infrastructure.Bluetooth;

/// <summary>What the connection writes to the log.</summary>
public sealed partial class Pm5ErgConnection : IErgConnection
{
    [LoggerMessage(Level = LogLevel.Warning, Message = "Ignored a malformed message {CharacteristicId} from PM5 {SerialNumber}.")]
    private static partial void LogMalformedMessage(ILogger logger, Guid characteristicId, string serialNumber, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not {Step} while closing PM5 {SerialNumber}.")]
    private static partial void LogCloseStepFailed(ILogger logger, string step, string serialNumber, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Lost the Bluetooth link with PM5 {SerialNumber}; reconnecting.")]
    private static partial void LogConnectionLost(ILogger logger, string serialNumber);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reconnection attempt {Attempt} to PM5 {SerialNumber} failed (limit {MaxAttempts} when no segment is waiting).")]
    private static partial void LogReconnectionAttemptFailed(ILogger logger, string serialNumber, int attempt, int maxAttempts, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Reconnected to PM5 {SerialNumber} at attempt {Attempt}.")]
    private static partial void LogReconnected(ILogger logger, string serialNumber, int attempt);

    [LoggerMessage(Level = LogLevel.Information, Message = "PM5 {SerialNumber} finished its segment while disconnected; closed it with its last status.")]
    private static partial void LogSegmentFinishedWhileDisconnected(ILogger logger, string serialNumber);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A command to PM5 {SerialNumber} was cut by a lost link; it will be sent again after reconnecting.")]
    private static partial void LogWriteInterrupted(ILogger logger, string serialNumber, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "PM5 {SerialNumber} cannot be read directly; the segment goes on with its next messages.")]
    private static partial void LogCannotRecoverByReading(ILogger logger, string serialNumber);

    [LoggerMessage(Level = LogLevel.Information, Message = "PM5 {SerialNumber} is still in workout state {State}; ending it before programming.")]
    private static partial void LogEndingPreviousWorkout(ILogger logger, string serialNumber, Pm5WorkoutState state);

    [LoggerMessage(Level = LogLevel.Information, Message = "Ignored an end-of-workout summary from PM5 {SerialNumber}: no segment was waiting for it or it repeats the last one.")]
    private static partial void LogSummaryIgnored(ILogger logger, string serialNumber);

    [LoggerMessage(Level = LogLevel.Information, Message = "PM5 {SerialNumber} took the workout ({WorkoutType}).")]
    private static partial void LogSegmentAccepted(ILogger logger, string serialNumber, Pm5WorkoutType workoutType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "PM5 {SerialNumber} did not take the workout (still {WorkoutType}) on attempt {Attempt}.")]
    private static partial void LogSegmentNotAccepted(ILogger logger, string serialNumber, Pm5WorkoutType? workoutType, int attempt);

    [LoggerMessage(Level = LogLevel.Warning, Message = "PM5 {SerialNumber} is not idle yet (rowing {RowingState}, workout {WorkoutState}); programming anyway.")]
    private static partial void LogMonitorNotIdle(ILogger logger, string serialNumber, Pm5RowingState? rowingState, Pm5WorkoutState? workoutState);

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not use message {CharacteristicId} from PM5 {SerialNumber}; it is ignored.")]
    private static partial void LogUnusableMessage(ILogger logger, Guid characteristicId, string serialNumber, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Programming a {WorkoutType} of {Segments} segment(s) on PM5 {SerialNumber}.")]
    private static partial void LogProgramming(ILogger logger, string serialNumber, Pm5WorkoutType workoutType, int segments);

    [LoggerMessage(Level = LogLevel.Information, Message = "PM5 {SerialNumber} ended the work of an interval and counts its rest; {Remaining} interval(s) still open.")]
    private static partial void LogRestStarted(ILogger logger, string serialNumber, int remaining);

    [LoggerMessage(Level = LogLevel.Information, Message = "PM5 {SerialNumber} closed {Count} interval(s); {Remaining} still to go.")]
    private static partial void LogIntervalsClosed(ILogger logger, string serialNumber, int count, int remaining);

    [LoggerMessage(Level = LogLevel.Warning, Message = "PM5 {SerialNumber} did not take the workout again; waiting, without sending anything, until the athlete moves it.")]
    private static partial void LogWaitingForMonitor(ILogger logger, string serialNumber);

    [LoggerMessage(Level = LogLevel.Warning, Message = "PM5 {SerialNumber} dropped the programmed workout (now {WorkoutType}); it will be programmed again once the flywheel stops.")]
    private static partial void LogWorkoutDropped(ILogger logger, string serialNumber, Pm5WorkoutType workoutType);

    [LoggerMessage(Level = LogLevel.Information, Message = "PM5 {SerialNumber} is back on its main screen.")]
    private static partial void LogLeft(ILogger logger, string serialNumber);

    [LoggerMessage(Level = LogLevel.Information, Message = "PM5 {SerialNumber} has the workout again.")]
    private static partial void LogWorkoutReprogrammed(ILogger logger, string serialNumber);

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not program PM5 {SerialNumber} again after it dropped the workout.")]
    private static partial void LogReprogrammingFailed(ILogger logger, string serialNumber, Exception exception);

    [LoggerMessage(Level = LogLevel.Debug, Message = "→ PM5 {SerialNumber}: {Frame}")]
    private static partial void LogFrameSent(ILogger logger, string serialNumber, Pm5Bytes frame);

    [LoggerMessage(Level = LogLevel.Debug, Message = "← PM5 {SerialNumber} {Characteristic}: {Payload}")]
    private static partial void LogMessageReceived(ILogger logger, string serialNumber, Pm5CharacteristicName characteristic, Pm5Bytes payload);

    [LoggerMessage(Level = LogLevel.Error, Message = "Gave up reconnecting to PM5 {SerialNumber}.")]
    private static partial void LogReconnectionAbandoned(ILogger logger, string serialNumber);
}
