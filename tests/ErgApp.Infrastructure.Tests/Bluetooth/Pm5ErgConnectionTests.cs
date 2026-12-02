using ErgApp.Application.Ergs;
using ErgApp.Concept2.Bluetooth;
using ErgApp.Concept2.Csafe;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;
using ErgApp.Infrastructure.Bluetooth;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

using Plugin.BLE.Abstractions.Contracts;
using Plugin.BLE.Abstractions.EventArgs;

namespace ErgApp.Infrastructure.Tests.Bluetooth;

public sealed partial class Pm5ErgConnectionTests
{
    private readonly IAdapter _adapter = Substitute.For<IAdapter>();
    private readonly IDevice _device = Substitute.For<IDevice>();
    private readonly ICharacteristic _generalStatus = Characteristic(Pm5Uuids.GeneralStatus);
    private readonly ICharacteristic _additionalStatus = Characteristic(Pm5Uuids.AdditionalStatus);
    private readonly ICharacteristic _additionalStatus2 = Characteristic(Pm5Uuids.AdditionalStatus2);
    private readonly ICharacteristic _strokeData = Characteristic(Pm5Uuids.AdditionalStrokeData);
    private readonly ICharacteristic _summary = Characteristic(Pm5Uuids.EndOfWorkoutSummary);
    private readonly ICharacteristic _drive = Characteristic(Pm5Uuids.StrokeData);
    private readonly ICharacteristic _control = Characteristic(Pm5Uuids.ControlReceive);
    private readonly FakeLogger _logger = new();
    private readonly FakeTimeProvider _time = new();
    private Pm5ReconnectionOptions _reconnectionOptions = new(maxAttempts: 1, attemptTimeout: TimeSpan.FromSeconds(10), delayBetweenAttempts: TimeSpan.FromSeconds(2));
    private Func<CancellationToken, Task<Pm5Characteristics>> _reconnect = _ => throw new InvalidOperationException("The PM5 is out of range.");

    [Fact]
    public async Task StartAsync_SubscribesToEveryStatusMessage()
    {
        await using Pm5ErgConnection connection = await StartConnectionAsync();

        await _generalStatus.Received(1).StartUpdatesAsync(Arg.Any<CancellationToken>());
        await _additionalStatus.Received(1).StartUpdatesAsync(Arg.Any<CancellationToken>());
        await _additionalStatus2.Received(1).StartUpdatesAsync(Arg.Any<CancellationToken>());
        await _strokeData.Received(1).StartUpdatesAsync(Arg.Any<CancellationToken>());
        await _summary.Received(1).StartUpdatesAsync(Arg.Any<CancellationToken>());
        await _control.DidNotReceive().StartUpdatesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ReadSamplesAsync_CombinesTheLatestMessages()
    {
        await using Pm5ErgConnection connection = await StartConnectionAsync();

        Notify(_additionalStatus, Pm5Payloads.AdditionalStatus(strokeRate: 26, heartRate: 140, machineType: 0));
        Notify(_strokeData, Pm5Payloads.AdditionalStrokeData(strokePowerWatts: 205));
        Notify(_generalStatus, Pm5Payloads.GeneralStatus(elapsedHundredths: 6000, distanceTenths: 2505));

        ErgSample sample = await FirstSampleAsync(connection);
        Assert.Equal(TimeSpan.FromSeconds(60), sample.ElapsedTime);
        Assert.Equal(Distance.FromMeters(250), sample.Distance);
        Assert.Equal(26, sample.StrokeRate);
        Assert.Equal(205, sample.Watts);
        Assert.Equal(140, sample.HeartRate);
    }

    [Fact]
    public async Task ReadSamplesAsync_CarriesTheDriveOfTheLastStroke()
    {
        await using Pm5ErgConnection connection = await StartConnectionAsync();

        await _drive.Received(1).StartUpdatesAsync(Arg.Any<CancellationToken>());
        Notify(_drive, [0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x8E, 0x50, 0x96, 0x00, 0x00, 0x00, 0x9D, 0x08, 0x14, 0x05, 0x94, 0x11, 0x05, 0x00]);
        Notify(_generalStatus, Pm5Payloads.GeneralStatus(elapsedHundredths: 1500, distanceTenths: 600));

        ErgSample sample = await FirstSampleAsync(connection);
        Assert.Equal(1.42, sample.Stroke!.DriveLengthMeters, precision: 6);
        Assert.Equal(59, Math.Round(sample.Stroke.AverageForceKilos));
    }

    [Fact]
    public async Task ReadSamplesAsync_IgnoresAndLogsAMalformedMessage()
    {
        await using Pm5ErgConnection connection = await StartConnectionAsync();

        Notify(_generalStatus, [0x01, 0x02]);
        Notify(_generalStatus, Pm5Payloads.GeneralStatus(elapsedHundredths: 1000, distanceTenths: 400));

        ErgSample sample = await FirstSampleAsync(connection);
        Assert.Equal(TimeSpan.FromSeconds(10), sample.ElapsedTime);
        FakeLogRecord record = Assert.Single(_logger.Collector.GetSnapshot(), record => record.Level >= LogLevel.Warning);
        Assert.Contains("malformed", record.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadSamplesAsync_TheAllZeroStatusABikeErgSendsWhenItDropsAWorkout_DoesNotBreakTheConnection()
    {
        await using Pm5ErgConnection connection = await StartConnectionAsync();

        Notify(_generalStatus, new byte[19]);
        Notify(_additionalStatus, new byte[17]);
        Notify(_additionalStatus2, new byte[20]);

        Assert.Equal(ErgConnectionState.Connected, connection.State);
    }

    [Fact]
    public async Task ReadSamplesAsync_LogsEveryMessageFromThePm5AsHexForDiagnosis()
    {
        await using Pm5ErgConnection connection = await StartConnectionAsync();

        Notify(_generalStatus, [0x01, 0x02]);

        FakeLogRecord record = Assert.Single(_logger.Collector.GetSnapshot(), record => record.Level == LogLevel.Debug);
        Assert.Contains("0031: 0102", record.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DisposeAsync_StopsUpdatesDisconnectsAndEndsTheSamples()
    {
        Pm5ErgConnection connection = await StartConnectionAsync();
        List<ErgConnectionState> states = [];
        connection.StateChanged += (_, state) => states.Add(state);

        await connection.DisposeAsync();

        await _generalStatus.Received(1).StopUpdatesAsync(Arg.Any<CancellationToken>());
        await _additionalStatus.Received(1).StopUpdatesAsync(Arg.Any<CancellationToken>());
        await _strokeData.Received(1).StopUpdatesAsync(Arg.Any<CancellationToken>());
        await _adapter.Received(1).DisconnectDeviceAsync(_device, Arg.Any<CancellationToken>());
        _generalStatus.Received(1).ValueUpdated -= Arg.Any<EventHandler<CharacteristicUpdatedEventArgs>>();
        Assert.Equal(ErgConnectionState.Disconnected, connection.State);
        Assert.Equal([ErgConnectionState.Disconnected], states);
        Assert.Empty(await ReadAllSamplesAsync(connection));
    }

    [Fact]
    public async Task DisposeAsync_WhenAStepFails_StillDisconnects()
    {
        Pm5ErgConnection connection = await StartConnectionAsync();
        _generalStatus.StopUpdatesAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("Link lost."));

        await connection.DisposeAsync();

        await _adapter.Received(1).DisconnectDeviceAsync(_device, Arg.Any<CancellationToken>());
        Assert.Single(_logger.Collector.GetSnapshot());
    }

    [Fact]
    public async Task DisposeAsync_CalledTwice_DisconnectsOnce()
    {
        Pm5ErgConnection connection = await StartConnectionAsync();

        await connection.DisposeAsync();
        await connection.DisposeAsync();

        await _adapter.Received(1).DisconnectDeviceAsync(_device, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task WhenTheDeviceIsLostAndDoesNotComeBack_TheSamplesEndWithConnectionLost()
    {
        await using Pm5ErgConnection connection = await StartConnectionAsync();

        LoseTheDevice();

        ErgConnectionLostException exception = await Assert.ThrowsAsync<ErgConnectionLostException>(() => ReadAllSamplesAsync(connection));
        Assert.Equal("430000001", exception.SerialNumber);
        Assert.Equal(ErgConnectionState.Disconnected, connection.State);
    }

    [Fact]
    public async Task WhenAnotherDeviceIsLost_KeepsReceivingSamples()
    {
        await using Pm5ErgConnection connection = await StartConnectionAsync();
        IDevice otherDevice = Substitute.For<IDevice>();
        otherDevice.Id.Returns(Guid.NewGuid());
        _device.Id.Returns(Guid.NewGuid());

        _adapter.DeviceConnectionLost += Raise.EventWith(_adapter, new DeviceErrorEventArgs { Device = otherDevice });
        Notify(_generalStatus, Pm5Payloads.GeneralStatus(elapsedHundredths: 1000, distanceTenths: 400));

        Assert.Equal(ErgConnectionState.Connected, connection.State);
        Assert.Equal(TimeSpan.FromSeconds(10), (await FirstSampleAsync(connection)).ElapsedTime);
    }

    [Fact]
    public async Task DisposeAsync_StopsListeningForLostConnections()
    {
        Pm5ErgConnection connection = await StartConnectionAsync();

        await connection.DisposeAsync();

        _adapter.Received(1).DeviceConnectionLost -= Arg.Any<EventHandler<DeviceErrorEventArgs>>();
    }

    [Fact]
    public async Task ProgramSegmentAsync_WritesTheSegmentProgramToTheControl()
    {
        await using Pm5ErgConnection connection = await StartConnectionAsync();

        await connection.ProgramSegmentAsync(new DistanceTarget(Distance.FromMeters(500)), CancellationToken.None);

        Pm5Writes.AssertSentAsPiecesOfAtMostTwentyBytes(_control, Pm5WorkoutProgram.FixedDistance(500, 500));
    }

    [Fact]
    public async Task ProgramSegmentAsync_WhenThePm5IsStillInAFinishedWorkout_EndsItBeforeProgramming()
    {
        await using Pm5ErgConnection connection = await StartConnectionAsync();
        Notify(_generalStatus, Pm5Payloads.GeneralStatus(elapsedHundredths: 10140, distanceTenths: 5000, workoutState: (byte)Pm5WorkoutState.WorkoutLogged, rowingState: 0));
        ThePm5TakesEveryProgramAs(Pm5WorkoutType.FixedDistanceSplits);

        await connection.ProgramSegmentAsync(new DistanceTarget(Distance.FromMeters(500)), CancellationToken.None);

        Pm5Writes.AssertSentAsPiecesOfAtMostTwentyBytes(_control, [.. Pm5WorkoutProgram.Terminate(), .. Pm5WorkoutProgram.FixedDistance(500, 500)]);
    }

    [Fact]
    public async Task ProgramSegmentAsync_BetweenSegmentsWhileStillRowing_DoesNotWaitForTheFlywheel()
    {
        await using Pm5ErgConnection connection = await StartConnectionAsync();
        ThePm5TakesEveryProgramAs(Pm5WorkoutType.FixedDistanceSplits);
        await connection.ProgramSegmentAsync(new DistanceTarget(Distance.FromMeters(500)), CancellationToken.None);
        Notify(_generalStatus, Pm5Payloads.GeneralStatus(elapsedHundredths: 9000, distanceTenths: 5000, workoutState: (byte)Pm5WorkoutState.WorkoutLogged, workoutType: (byte)Pm5WorkoutType.FixedDistanceSplits, rowingState: 1));

        await connection.ProgramSegmentAsync(new DistanceTarget(Distance.FromMeters(500)), CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(3));
    }

    [Fact]
    public async Task ProgramSegmentAsync_OnceTaken_IsPreparingAndThenReadyAfterTheSettleTime()
    {
        await using Pm5ErgConnection connection = await StartConnectionAsync();
        Notify(_generalStatus, Pm5Payloads.GeneralStatus(elapsedHundredths: 0, distanceTenths: 0, workoutState: (byte)Pm5WorkoutState.WaitToBegin, workoutType: (byte)Pm5WorkoutType.JustRowSplits, rowingState: 0));
        ThePm5TakesEveryProgramAs(Pm5WorkoutType.FixedDistanceSplits);
        List<ErgReadiness> changes = [];
        connection.ReadinessChanged += (_, readiness) => { lock (changes) { changes.Add(readiness); } };

        await connection.ProgramSegmentAsync(new DistanceTarget(Distance.FromMeters(500)), CancellationToken.None);
        Assert.Equal(ErgReadiness.Preparing, connection.Readiness);
        await WaitForReadinessAsync(connection, ErgReadiness.Ready);

        lock (changes)
        {
            Assert.Equal([ErgReadiness.Preparing, ErgReadiness.Ready], changes);
        }
    }

    [Fact]
    public async Task WhenThePm5DropsTheWorkoutBecauseTheAthleteStartedTooSoon_AsksToStopAndProgramsItAgain()
    {
        await using Pm5ErgConnection connection = await StartConnectionAsync();
        Notify(_generalStatus, Pm5Payloads.GeneralStatus(elapsedHundredths: 0, distanceTenths: 0, workoutState: (byte)Pm5WorkoutState.WaitToBegin, workoutType: (byte)Pm5WorkoutType.JustRowSplits, rowingState: 0));
        ThePm5TakesEveryProgramAs(Pm5WorkoutType.FixedDistanceSplits);
        await connection.ProgramSegmentAsync(new DistanceTarget(Distance.FromMeters(500)), CancellationToken.None);
        _control.ClearReceivedCalls();

        Notify(_generalStatus, Pm5Payloads.GeneralStatus(elapsedHundredths: 49, distanceTenths: 0, workoutState: (byte)Pm5WorkoutState.WaitToBegin, workoutType: (byte)Pm5WorkoutType.JustRowSplits, rowingState: 1));
        await WaitForReadinessAsync(connection, ErgReadiness.StopToReprogram);
        Assert.Empty(Pm5Writes.To(_control));

        Notify(_generalStatus, Pm5Payloads.GeneralStatus(elapsedHundredths: 0, distanceTenths: 0, workoutState: (byte)Pm5WorkoutState.WaitToBegin, workoutType: (byte)Pm5WorkoutType.JustRowNoSplits, rowingState: 0));
        await WaitForReadinessAsync(connection, ErgReadiness.Ready);

        Pm5Writes.AssertSentAsPiecesOfAtMostTwentyBytes(_control, Pm5WorkoutProgram.FixedDistance(500, 500));
    }

    [Fact]
    public async Task WhenThePm5WillNotTakeItAgain_SendsNothingMoreUntilTheAthleteMovesTheMachine()
    {
        // As in a BikeErg asking to calibrate: the monitor drops the piece and sits on its own screen.
        await using Pm5ErgConnection connection = await StartConnectionAsync();
        Notify(_generalStatus, Pm5Payloads.GeneralStatus(elapsedHundredths: 0, distanceTenths: 0, workoutState: (byte)Pm5WorkoutState.WaitToBegin, workoutType: (byte)Pm5WorkoutType.JustRowSplits, rowingState: 0));
        ThePm5TakesEveryProgramAs(Pm5WorkoutType.FixedDistanceSplits);
        await connection.ProgramSegmentAsync(new DistanceTarget(Distance.FromMeters(500)), CancellationToken.None);
        _control.WriteAsync(Arg.Any<byte[]>(), Arg.Any<CancellationToken>()).Returns(0);

        Notify(_generalStatus, Pm5Payloads.GeneralStatus(elapsedHundredths: 54, distanceTenths: 13, workoutState: (byte)Pm5WorkoutState.WaitToBegin, workoutType: (byte)Pm5WorkoutType.JustRowSplits, rowingState: 1));
        Notify(_generalStatus, Pm5Payloads.GeneralStatus(elapsedHundredths: 0, distanceTenths: 0, workoutState: (byte)Pm5WorkoutState.WaitToBegin, workoutType: (byte)Pm5WorkoutType.JustRowNoSplits, rowingState: 0));
        await WaitForReadinessAsync(connection, ErgReadiness.FinishOnMonitor);
        _control.ClearReceivedCalls();
        await Task.Delay(1500);
        Assert.Empty(Pm5Writes.To(_control));

        ThePm5TakesEveryProgramAs(Pm5WorkoutType.FixedDistanceSplits);
        Notify(_generalStatus, Pm5Payloads.GeneralStatus(elapsedHundredths: 20, distanceTenths: 5, workoutState: (byte)Pm5WorkoutState.WaitToBegin, workoutType: (byte)Pm5WorkoutType.JustRowSplits, rowingState: 1));
        await WaitForReadinessAsync(connection, ErgReadiness.StopToReprogram);
        Notify(_generalStatus, Pm5Payloads.GeneralStatus(elapsedHundredths: 0, distanceTenths: 0, workoutState: (byte)Pm5WorkoutState.WaitToBegin, workoutType: (byte)Pm5WorkoutType.JustRowNoSplits, rowingState: 0));
        await WaitForReadinessAsync(connection, ErgReadiness.Ready);
    }

    [Fact]
    public async Task WhenOurOwnTerminateLeavesJustRow_DoesNotTakeItForADroppedWorkout()
    {
        await using Pm5ErgConnection connection = await StartConnectionAsync();
        Notify(_generalStatus, Pm5Payloads.GeneralStatus(elapsedHundredths: 0, distanceTenths: 0, workoutState: (byte)Pm5WorkoutState.WaitToBegin, workoutType: (byte)Pm5WorkoutType.JustRowSplits, rowingState: 0));
        ThePm5TakesEveryProgramAs(Pm5WorkoutType.FixedDistanceSplits);
        await connection.ProgramSegmentAsync(new DistanceTarget(Distance.FromMeters(500)), CancellationToken.None);

        await connection.TerminateSegmentAsync(CancellationToken.None);
        Notify(_generalStatus, Pm5Payloads.GeneralStatus(elapsedHundredths: 0, distanceTenths: 0, workoutState: (byte)Pm5WorkoutState.WaitToBegin, workoutType: (byte)Pm5WorkoutType.JustRowSplits, rowingState: 0));
        await Task.Delay(200);

        Assert.Equal(ErgReadiness.Idle, connection.Readiness);
    }

    [Fact]
    public async Task LeaveAsync_AfterAFinishedWorkout_EndsItAndGoesBackToTheMainScreen()
    {
        await using Pm5ErgConnection connection = await StartConnectionAsync();
        Notify(_generalStatus, Pm5Payloads.GeneralStatus(elapsedHundredths: 9000, distanceTenths: 5000, workoutState: (byte)Pm5WorkoutState.WorkoutLogged, workoutType: (byte)Pm5WorkoutType.FixedDistanceSplits, rowingState: 1));

        await connection.LeaveAsync(CancellationToken.None);

        Pm5Writes.AssertSentAsPiecesOfAtMostTwentyBytes(_control, [.. Pm5WorkoutProgram.Terminate(), .. Pm5WorkoutProgram.MainScreen()]);
    }

    [Fact]
    public async Task ProgramSegmentAsync_FirstProgramOfTheConnection_SetsTheMonitorClockFirst()
    {
        await using Pm5ErgConnection connection = await StartConnectionAsync();

        await connection.ProgramSegmentAsync(new DistanceTarget(Distance.FromMeters(500)), CancellationToken.None);
        await connection.ProgramSegmentAsync(new DistanceTarget(Distance.FromMeters(500)), CancellationToken.None);

        byte[] clock = Pm5WorkoutProgram.SetDateTime(_time.GetLocalNow().DateTime);
        byte[] program = Pm5WorkoutProgram.FixedDistance(500, 500);
        Assert.Equal([.. clock, .. program, .. program], Pm5Writes.To(_control).SelectMany(write => write).ToArray());
    }

    [Fact]
    public async Task ProgramSegmentAsync_WhenThePm5KeepsJustRow_TriesAgainAndThenSaysItWasNotTaken()
    {
        await using Pm5ErgConnection connection = await StartConnectionAsync();
        Notify(_generalStatus, Pm5Payloads.GeneralStatus(elapsedHundredths: 0, distanceTenths: 0, workoutState: (byte)Pm5WorkoutState.WaitToBegin, workoutType: (byte)Pm5WorkoutType.JustRowSplits, rowingState: 0));

        await Assert.ThrowsAsync<Pm5ProtocolException>(() => connection.ProgramSegmentAsync(new DistanceTarget(Distance.FromMeters(500)), CancellationToken.None));

        byte[] program = Pm5WorkoutProgram.FixedDistance(500, 500);
        byte[] terminate = Pm5WorkoutProgram.Terminate();
        Pm5Writes.AssertSentAsPiecesOfAtMostTwentyBytes(_control, [.. program, .. terminate, .. program, .. terminate]);
    }

    [Fact]
    public async Task ProgramSegmentAsync_WhileTheFlywheelStillSpins_WaitsForItToStopBeforeProgramming()
    {
        await using Pm5ErgConnection connection = await StartConnectionAsync();
        Notify(_generalStatus, Pm5Payloads.GeneralStatus(elapsedHundredths: 0, distanceTenths: 0, workoutState: (byte)Pm5WorkoutState.WaitToBegin, workoutType: (byte)Pm5WorkoutType.JustRowSplits, rowingState: 1));
        ThePm5TakesEveryProgramAs(Pm5WorkoutType.FixedDistanceSplits);

        Task programming = connection.ProgramSegmentAsync(new DistanceTarget(Distance.FromMeters(500)), CancellationToken.None);
        await Task.Delay(100);
        Assert.Empty(Pm5Writes.WithoutClockFrames([.. Pm5Writes.To(_control).SelectMany(write => write)]));
        Notify(_generalStatus, Pm5Payloads.GeneralStatus(elapsedHundredths: 0, distanceTenths: 0, workoutState: (byte)Pm5WorkoutState.WaitToBegin, workoutType: (byte)Pm5WorkoutType.JustRowSplits, rowingState: 0));

        await programming.WaitAsync(TimeSpan.FromSeconds(5));
        Pm5Writes.AssertSentAsPiecesOfAtMostTwentyBytes(_control, Pm5WorkoutProgram.FixedDistance(500, 500));
    }

    [Fact]
    public async Task WaitForSegmentMeasurementAsync_ASummaryWithoutASegmentOrRepeated_IsNotTakenForTheNextSegment()
    {
        await using Pm5ErgConnection connection = await StartConnectionAsync();
        byte[] summary = Pm5Payloads.EndOfWorkoutSummary(elapsedHundredths: 10140, distanceTenths: 5000, averageStrokeRate: 30);
        Notify(_summary, summary);
        await connection.ProgramSegmentAsync(new DistanceTarget(Distance.FromMeters(500)), CancellationToken.None);
        Task<SegmentMeasurement> waiting = connection.WaitForSegmentMeasurementAsync(CancellationToken.None);

        Notify(_summary, summary);

        await Task.Delay(100);
        Assert.False(waiting.IsCompleted);
    }

    [Fact]
    public async Task WaitForSegmentMeasurementAsync_TwoShortSegmentsInTheSameMinute_BothFinish()
    {
        await using Pm5ErgConnection connection = await StartConnectionAsync();
        await connection.ProgramSegmentAsync(new DistanceTarget(Distance.FromMeters(100)), CancellationToken.None);
        Task<SegmentMeasurement> first = connection.WaitForSegmentMeasurementAsync(CancellationToken.None);
        Notify(_summary, Pm5Payloads.EndOfWorkoutSummary(elapsedHundredths: 1900, distanceTenths: 1000, averageStrokeRate: 32));
        await first.WaitAsync(TimeSpan.FromSeconds(5));

        await connection.ProgramSegmentAsync(new DistanceTarget(Distance.FromMeters(100)), CancellationToken.None);
        Task<SegmentMeasurement> second = connection.WaitForSegmentMeasurementAsync(CancellationToken.None);
        Notify(_summary, Pm5Payloads.EndOfWorkoutSummary(elapsedHundredths: 2050, distanceTenths: 1000, averageStrokeRate: 33));

        Assert.Equal(TimeSpan.FromSeconds(20.5), (await second.WaitAsync(TimeSpan.FromSeconds(5))).ElapsedTime);
    }

    [Fact]
    public async Task ProgramSegmentAsync_AfterClosing_Throws()
    {
        Pm5ErgConnection connection = await StartConnectionAsync();
        await connection.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(
            () => connection.ProgramSegmentAsync(new DistanceTarget(Distance.FromMeters(500)), CancellationToken.None));
    }

    [Fact]
    public async Task WaitForSegmentMeasurementAsync_ReturnsTheMeasurementWhenTheSummaryArrives()
    {
        await using Pm5ErgConnection connection = await StartConnectionAsync();
        await connection.ProgramSegmentAsync(new DistanceTarget(Distance.FromMeters(500)), CancellationToken.None);
        Task<SegmentMeasurement> waiting = connection.WaitForSegmentMeasurementAsync(CancellationToken.None);

        Notify(_additionalStatus2, Pm5Payloads.AdditionalStatus2(averagePowerWatts: 310, totalCalories: 28));
        Notify(_summary, Pm5Payloads.EndOfWorkoutSummary(elapsedHundredths: 10140, distanceTenths: 5000, averageStrokeRate: 30));

        SegmentMeasurement measurement = await waiting.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(Distance.FromMeters(500), measurement.Distance);
        Assert.Equal(TimeSpan.FromSeconds(101.4), measurement.ElapsedTime);
        Assert.Equal(30, measurement.AverageStrokeRate);
        Assert.Equal(310, measurement.AverageWatts);
        Assert.Equal(28, measurement.Calories);
    }

    [Fact]
    public async Task WaitForSegmentMeasurementAsync_WhenTheDeviceIsLostAndDoesNotComeBack_ThrowsConnectionLost()
    {
        await using Pm5ErgConnection connection = await StartConnectionAsync();
        Task<SegmentMeasurement> waiting = connection.WaitForSegmentMeasurementAsync(CancellationToken.None);

        LoseTheDevice();

        await Assert.ThrowsAsync<ErgConnectionLostException>(() => waiting.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task TerminateSegmentAsync_MidSegment_ReturnsWhatWasDoneAndTerminates()
    {
        await using Pm5ErgConnection connection = await StartConnectionAsync();
        Notify(_additionalStatus, Pm5Payloads.AdditionalStatus(strokeRate: 31, heartRate: 160, machineType: 0));
        Notify(_additionalStatus2, Pm5Payloads.AdditionalStatus2(averagePowerWatts: 280, totalCalories: 12));
        Notify(_generalStatus, Pm5Payloads.GeneralStatus(elapsedHundredths: 6000, distanceTenths: 2507));

        SegmentMeasurement? partial = await connection.TerminateSegmentAsync(CancellationToken.None);

        Assert.NotNull(partial);
        Assert.Equal(Distance.FromMeters(250), partial.Distance);
        Assert.Equal(TimeSpan.FromSeconds(60), partial.ElapsedTime);
        Assert.Equal(12, partial.Calories);
        Assert.Equal(280, partial.AverageWatts);
        byte[] terminateFrame = Pm5WorkoutProgram.Terminate();
        await _control.Received(1).WriteAsync(Arg.Is<byte[]>(frame => frame.SequenceEqual(terminateFrame)), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TerminateSegmentAsync_BeforeStarting_ReturnsNothingButStillTerminates()
    {
        await using Pm5ErgConnection connection = await StartConnectionAsync();
        Notify(_generalStatus, Pm5Payloads.GeneralStatus(elapsedHundredths: 0, distanceTenths: 0, workoutState: (byte)Pm5WorkoutState.WaitToBegin));

        SegmentMeasurement? partial = await connection.TerminateSegmentAsync(CancellationToken.None);

        Assert.Null(partial);
        await _control.Received(1).WriteAsync(Arg.Any<byte[]>(), Arg.Any<CancellationToken>());
    }

    private async Task<Pm5ErgConnection> StartConnectionAsync()
    {
        Pm5ErgConnection connection = new(
            _adapter,
            _device,
            "430000001",
            MachineType.RowErg,
            new Pm5Characteristics(_generalStatus, _additionalStatus, _additionalStatus2, _strokeData, _summary, _control, StrokeData: _drive),
            new Pm5Reconnection(token => _reconnect(token), _reconnectionOptions, _time),
            _logger,
            new Pm5ProgrammingOptions(TimeSpan.FromMilliseconds(300), TimeSpan.FromMilliseconds(300), TimeSpan.FromMilliseconds(100)));
        await connection.StartAsync(CancellationToken.None);
        return connection;
    }

    private static async Task WaitForReadinessAsync(Pm5ErgConnection connection, ErgReadiness readiness)
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
        while (connection.Readiness != readiness)
        {
            await Task.Delay(10, timeout.Token);
        }
    }

    private void ThePm5TakesEveryProgramAs(Pm5WorkoutType workoutType)
    {
        bool isProgram = false;
        _control.WriteAsync(Arg.Any<byte[]>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                byte[] piece = call.Arg<byte[]>();
                if (piece[0] == 0xF1)
                {
                    isProgram = piece.Length > 4 && piece[1] == 0x76 && piece[3] == 0x01;
                }

                if (isProgram && piece[^1] == 0xF2)
                {
                    Notify(_generalStatus, Pm5Payloads.GeneralStatus(elapsedHundredths: 0, distanceTenths: 0, workoutState: (byte)Pm5WorkoutState.WaitToBegin, workoutType: (byte)workoutType, rowingState: 0));
                }

                return 0;
            });
    }

    private void LoseTheDevice()
    {
        _adapter.DeviceConnectionLost += Raise.EventWith(_adapter, new DeviceErrorEventArgs { Device = _device });
    }

    private static async Task<ErgSample> FirstSampleAsync(Pm5ErgConnection connection)
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
        await foreach (ErgSample sample in connection.ReadSamplesAsync(timeout.Token))
        {
            return sample;
        }

        throw new InvalidOperationException("The connection produced no sample.");
    }

    private static async Task<List<ErgSample>> ReadAllSamplesAsync(Pm5ErgConnection connection)
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
        List<ErgSample> samples = [];
        await foreach (ErgSample sample in connection.ReadSamplesAsync(timeout.Token))
        {
            samples.Add(sample);
        }

        return samples;
    }

    private static void Notify(ICharacteristic characteristic, byte[] payload)
    {
        characteristic.Value.Returns(payload);
        characteristic.ValueUpdated += Raise.EventWith(characteristic, new CharacteristicUpdatedEventArgs(characteristic));
    }

    private static ICharacteristic Characteristic(Guid id)
    {
        ICharacteristic characteristic = Substitute.For<ICharacteristic>();
        characteristic.Id.Returns(id);
        characteristic.CanRead.Returns(true);
        return characteristic;
    }
}
