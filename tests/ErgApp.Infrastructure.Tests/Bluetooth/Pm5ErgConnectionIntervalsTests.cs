using ErgApp.Application.Ergs;
using ErgApp.Concept2.Bluetooth;
using ErgApp.Concept2.Csafe;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;
using ErgApp.Infrastructure.Bluetooth;

using NSubstitute;

using Plugin.BLE.Abstractions.Contracts;

namespace ErgApp.Infrastructure.Tests.Bluetooth;

/// <summary>Consecutive segments on one PM5 as a variable interval workout.</summary>
public sealed partial class Pm5ErgConnectionTests
{
    private readonly ICharacteristic _split = Characteristic(Pm5Uuids.SplitIntervalData);
    private readonly ICharacteristic _additionalSplit = Characteristic(Pm5Uuids.AdditionalSplitIntervalData);

    [Fact]
    public async Task MaximumSegmentsPerProgram_WithoutTheSplitIntervalData_IsOneAtATime()
    {
        await using Pm5ErgConnection connection = await StartConnectionAsync();

        Assert.Equal(1, connection.MaximumSegmentsPerProgram);
    }

    [Fact]
    public async Task MaximumSegmentsPerProgram_WithTheSplitIntervalData_IsThePm5Maximum()
    {
        await using Pm5ErgConnection connection = await StartConnectionWithSplitsAsync();

        Assert.Equal(50, connection.MaximumSegmentsPerProgram);
        await _split.Received(1).StartUpdatesAsync(Arg.Any<CancellationToken>());
        await _additionalSplit.Received(1).StartUpdatesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ProgramSegmentsAsync_SeveralSegments_SendsAVariableIntervalWorkoutAndWaitsForThePm5ToTakeIt()
    {
        await using Pm5ErgConnection connection = await StartConnectionWithSplitsAsync();
        Notify(_generalStatus, Pm5Payloads.GeneralStatus(elapsedHundredths: 0, distanceTenths: 0, workoutState: (byte)Pm5WorkoutState.WaitToBegin, workoutType: (byte)Pm5WorkoutType.JustRowSplits, rowingState: 0));
        ThePm5TakesTheLastFrameAs(Pm5WorkoutType.VariableInterval);

        await connection.ProgramSegmentsAsync(TwoBikeSegments(), CancellationToken.None);

        IReadOnlyList<byte[]> frames = Pm5WorkoutProgram.VariableIntervals([Pm5Interval.OfDistance(1000), Pm5Interval.OfDistance(800)]);
        Pm5Writes.AssertSentAsPiecesOfAtMostTwentyBytes(_control, [.. frames.SelectMany(frame => frame)]);
        await WaitForReadinessAsync(connection, ErgReadiness.Ready);
    }

    [Fact]
    public async Task EachIntervalTheMonitorCloses_IsASegmentMeasurementAndTheEndClosesTheLastOne()
    {
        await using Pm5ErgConnection connection = await StartConnectionWithSplitsAsync();
        ThePm5TakesTheLastFrameAs(Pm5WorkoutType.VariableInterval);
        await connection.ProgramSegmentsAsync(TwoBikeSegments(), CancellationToken.None);
        await WaitForReadinessAsync(connection, ErgReadiness.Ready);

        Notify(_split, Pm5Payloads.SplitIntervalData(intervalTenths: 1200, intervalMeters: 1000, intervalNumber: 1));
        Notify(_additionalSplit, Pm5Payloads.AdditionalSplitIntervalData(averageStrokeRate: 80, workHeartRate: 255, calories: 25, powerWatts: 300, intervalNumber: 1));
        SegmentMeasurement first = await connection.WaitForSegmentMeasurementAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(Distance.FromMeters(1000), first.Distance);
        Assert.Equal(TimeSpan.FromSeconds(120), first.ElapsedTime);
        Assert.Null(first.AverageHeartRate);
        Assert.Equal(ErgReadiness.Ready, connection.Readiness);

        Notify(_summary, Pm5Payloads.EndOfWorkoutSummary(elapsedHundredths: 21000, distanceTenths: 18000, averageStrokeRate: 82));
        SegmentMeasurement second = await connection.WaitForSegmentMeasurementAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(Distance.FromMeters(800), second.Distance);
        Assert.Equal(TimeSpan.FromSeconds(90), second.ElapsedTime);
        Assert.Equal(ErgReadiness.Idle, connection.Readiness);
    }

    [Fact]
    public async Task APieceWithSplits_KeepsEachSplitTheMonitorCloses_WithItsAverages()
    {
        await using Pm5ErgConnection connection = await StartConnectionWithSplitsAsync();
        Notify(_generalStatus, Pm5Payloads.GeneralStatus(elapsedHundredths: 0, distanceTenths: 0, workoutState: (byte)Pm5WorkoutState.WaitToBegin, workoutType: (byte)Pm5WorkoutType.JustRowSplits, rowingState: 0));
        ThePm5TakesEveryProgramAs(Pm5WorkoutType.FixedTimeSplits);
        await connection.ProgramSegmentsAsync([new ErgInterval(new TimeTarget(TimeSpan.FromMinutes(4)), split: new TimeTarget(TimeSpan.FromMinutes(2)))], CancellationToken.None);

        Notify(_additionalSplit, Pm5Payloads.AdditionalSplitIntervalData(averageStrokeRate: 84, workHeartRate: 140, calories: 18, powerWatts: 210, intervalNumber: 1));
        Notify(_split, Pm5Payloads.SplitIntervalData(intervalTenths: 1200, intervalMeters: 1210, intervalNumber: 1));
        Notify(_split, Pm5Payloads.SplitIntervalData(intervalTenths: 1200, intervalMeters: 1190, intervalNumber: 2));
        Notify(_summary, Pm5Payloads.EndOfWorkoutSummary(elapsedHundredths: 24000, distanceTenths: 24000, averageStrokeRate: 84));
        SegmentMeasurement piece = await connection.WaitForSegmentMeasurementAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(2, piece.Splits.Count);
        SplitMeasurement first = piece.Splits[0];
        Assert.Equal((1, 1210, TimeSpan.FromMinutes(2), 84, 210, 18, 140), (first.Number, first.Distance.Meters, first.ElapsedTime, first.AverageStrokeRate, first.AverageWatts, first.Calories, first.HeartRate));
        Assert.Equal((2, 1190, (int?)null), (piece.Splits[1].Number, piece.Splits[1].Distance.Meters, piece.Splits[1].AverageWatts));
    }

    [Fact]
    public async Task WhenTheLastIntervalArrivesBeforeTheSummary_TheSummaryIsNotASecondMeasurement()
    {
        await using Pm5ErgConnection connection = await StartConnectionWithSplitsAsync();
        ThePm5TakesTheLastFrameAs(Pm5WorkoutType.VariableInterval);
        await connection.ProgramSegmentsAsync(TwoBikeSegments(), CancellationToken.None);

        for (byte number = 1; number <= 2; number++)
        {
            Notify(_split, Pm5Payloads.SplitIntervalData(intervalTenths: 1200, intervalMeters: 1000, intervalNumber: number));
            Notify(_additionalSplit, Pm5Payloads.AdditionalSplitIntervalData(averageStrokeRate: 80, workHeartRate: 150, calories: 25, powerWatts: 300, intervalNumber: number));
        }

        Notify(_summary, Pm5Payloads.EndOfWorkoutSummary(elapsedHundredths: 24000, distanceTenths: 20000, averageStrokeRate: 82));

        await connection.WaitForSegmentMeasurementAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
        await connection.WaitForSegmentMeasurementAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
        using CancellationTokenSource shortWait = new(TimeSpan.FromMilliseconds(200));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => connection.WaitForSegmentMeasurementAsync(shortWait.Token));
    }

    [Fact]
    public async Task LiveSamples_ShowTheCurrentIntervalOnly()
    {
        await using Pm5ErgConnection connection = await StartConnectionWithSplitsAsync();
        ThePm5TakesTheLastFrameAs(Pm5WorkoutType.VariableInterval);
        await connection.ProgramSegmentsAsync(TwoBikeSegments(), CancellationToken.None);
        Notify(_generalStatus, Pm5Payloads.GeneralStatus(elapsedHundredths: 12000, distanceTenths: 10000, workoutType: (byte)Pm5WorkoutType.VariableInterval));
        Notify(_split, Pm5Payloads.SplitIntervalData(intervalTenths: 1200, intervalMeters: 1000, intervalNumber: 1));
        Notify(_additionalSplit, Pm5Payloads.AdditionalSplitIntervalData(averageStrokeRate: 80, workHeartRate: 150, calories: 25, powerWatts: 300, intervalNumber: 1));
        await connection.WaitForSegmentMeasurementAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));

        Notify(_generalStatus, Pm5Payloads.GeneralStatus(elapsedHundredths: 13000, distanceTenths: 10800, workoutType: (byte)Pm5WorkoutType.VariableInterval));

        List<ErgSample> samples = await SamplesSoFarAsync(connection);
        Assert.Equal(TimeSpan.FromSeconds(10), samples[^1].ElapsedTime);
        Assert.Equal(Distance.FromMeters(80), samples[^1].Distance);
    }

    [Fact]
    public async Task TerminateSegmentAsync_InTheMiddleOfAnInterval_ReportsThatIntervalSoFar()
    {
        await using Pm5ErgConnection connection = await StartConnectionWithSplitsAsync();
        ThePm5TakesTheLastFrameAs(Pm5WorkoutType.VariableInterval);
        await connection.ProgramSegmentsAsync(TwoBikeSegments(), CancellationToken.None);
        Notify(_generalStatus, Pm5Payloads.GeneralStatus(elapsedHundredths: 12000, distanceTenths: 10000, workoutType: (byte)Pm5WorkoutType.VariableInterval));
        Notify(_split, Pm5Payloads.SplitIntervalData(intervalTenths: 1200, intervalMeters: 1000, intervalNumber: 1));
        Notify(_additionalSplit, Pm5Payloads.AdditionalSplitIntervalData(averageStrokeRate: 80, workHeartRate: 150, calories: 25, powerWatts: 300, intervalNumber: 1));
        Notify(_generalStatus, Pm5Payloads.GeneralStatus(elapsedHundredths: 15000, distanceTenths: 12500, workoutType: (byte)Pm5WorkoutType.VariableInterval));

        SegmentMeasurement? partial = await connection.TerminateSegmentAsync(CancellationToken.None);

        Assert.NotNull(partial);
        Assert.Equal(TimeSpan.FromSeconds(30), partial.ElapsedTime);
        Assert.Equal(Distance.FromMeters(250), partial.Distance);
    }

    [Fact]
    public async Task ProgramSegmentsAsync_MoreThanThePm5Takes_Throws()
    {
        await using Pm5ErgConnection connection = await StartConnectionAsync();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => connection.ProgramSegmentsAsync(TwoBikeSegments(), CancellationToken.None));
    }

    private static List<ErgInterval> TwoBikeSegments() =>
    [
        new ErgInterval(new DistanceTarget(Distance.FromMeters(1000))),
        new ErgInterval(new DistanceTarget(Distance.FromMeters(800))),
    ];

    private async Task<Pm5ErgConnection> StartConnectionWithSplitsAsync()
    {
        Pm5ErgConnection connection = new(
            _adapter,
            _device,
            "430000001",
            MachineType.BikeErg,
            new Pm5Characteristics(_generalStatus, _additionalStatus, _additionalStatus2, _strokeData, _summary, _control, SplitIntervalData: _split, AdditionalSplitIntervalData: _additionalSplit),
            new Pm5Reconnection(token => _reconnect(token), _reconnectionOptions, _time),
            _logger,
            new Pm5ProgrammingOptions(TimeSpan.FromMilliseconds(300), TimeSpan.FromMilliseconds(300), TimeSpan.FromMilliseconds(100)));
        await connection.StartAsync(CancellationToken.None);
        return connection;
    }

    /// <summary>The PM5 shows the new workout type once the frame with the workout screen, the last one, has arrived.</summary>
    private void ThePm5TakesTheLastFrameAs(Pm5WorkoutType workoutType)
    {
        List<byte> frame = [];
        _control.WriteAsync(Arg.Any<byte[]>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                byte[] piece = call.Arg<byte[]>();
                if (piece[0] == 0xF1)
                {
                    frame.Clear();
                }

                frame.AddRange(piece);
                if (piece[^1] == 0xF2 && CsafeFrame.TryOpen([.. frame], out byte[] contents) && contents.Length >= 6 && contents[^4..] is [0x13, 0x02, 0x01, 0x01])
                {
                    Notify(_generalStatus, Pm5Payloads.GeneralStatus(elapsedHundredths: 0, distanceTenths: 0, workoutState: (byte)Pm5WorkoutState.WaitToBegin, workoutType: (byte)workoutType, rowingState: 0));
                }

                return 0;
            });
    }

    private static async Task<List<ErgSample>> SamplesSoFarAsync(Pm5ErgConnection connection)
    {
        List<ErgSample> samples = [];
        using CancellationTokenSource stop = new(TimeSpan.FromMilliseconds(300));
        try
        {
            await foreach (ErgSample sample in connection.ReadSamplesAsync(stop.Token))
            {
                samples.Add(sample);
            }
        }
        catch (OperationCanceledException)
        {
        }

        return samples;
    }
}
