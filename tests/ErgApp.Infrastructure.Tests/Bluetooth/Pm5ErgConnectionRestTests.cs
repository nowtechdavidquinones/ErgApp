using ErgApp.Application.Ergs;
using ErgApp.Concept2.Bluetooth;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;
using ErgApp.Infrastructure.Bluetooth;

namespace ErgApp.Infrastructure.Tests.Bluetooth;

/// <summary>
/// The rests a PM5 counts inside a variable interval workout. The messages are those of a real RowErg (firmware 459.009),
/// 300 m with a minute of rest: the PM5 sends each interval when its rest is over, and starts counting the next one
/// (strokes back at zero) a moment before.
/// </summary>
public sealed partial class Pm5ErgConnectionTests
{
    /// <summary>The end of the second 300 m: work, the rest it starts, and the end of that rest a minute later.</summary>
    private static readonly (string Characteristic, string Payload)[] s_endOfAnIntervalAndItsRest =
    [
        ("0031", "3519008F0B0008010501044001002C0100807D"),
        ("0032", "35190087111CFFB72BA429000070170000"),
        ("0033", "351900010E0115009E2A0E0115006B1800000000"),
        ("0036", "241900FD0093042000410000000000"),
        ("0031", "831900B20B0008010501044001002C0100807D"),
        ("0032", "83190087111CFFB72BA429000070170000"),
        ("0033", "831900010E0115009E2A0E0115006B1800000000"),
        ("rest", string.Empty),
        ("0031", "9C1900BC0B0008020301046C02002C0100807D"),
        ("0032", "9C190087111CFFB72BA929000070170000"),
        ("0033", "9C1900020E011600A42A0D011600961900000000"),
        ("0031", "AD1C00870C0008020300008002002C0100807E"),
        ("0032", "AD1C00E8101CFF512DA9291400B9000000"),
        ("0033", "AD1C0002FE000000A42A0D011600961900000000"),
        ("end of rest", string.Empty),
        ("0036", "000000000000000000000000000000"),
        ("0031", "00000000000008010500008002002C01008000"),
        ("0032", "000000000000FF00000000000070170000"),
        ("0033", "0000000200000000000000000000961900000000"),
        ("0037", "0300000000008F02002C01003C0014000102"),
        ("0038", "0300001D000043041600C904E4110D017D0200"),
        ("0031", "06000000000008010500018002002C01008000"),
    ];

    [Fact]
    public async Task WhenThePm5StartsARest_ItSaysSoThere_AndTheIntervalComesWithItsStrokesWhenTheRestEnds()
    {
        await using Pm5ErgConnection connection = await StartConnectionWithSplitsAsync();
        ThePm5TakesTheLastFrameAs(Pm5WorkoutType.VariableInterval);
        await connection.ProgramSegmentsAsync(ThreeHundredsWithARest(), CancellationToken.None);
        await WaitForReadinessAsync(connection, ErgReadiness.Ready);
        List<string> heard = [];
        connection.RestStarted += (_, _) => heard.Add("rest started");

        Task<SegmentMeasurement> interval = connection.WaitForSegmentMeasurementAsync(CancellationToken.None);
        foreach ((string characteristic, string payload) in s_endOfAnIntervalAndItsRest)
        {
            switch (characteristic)
            {
                case "rest":
                case "end of rest":
                    heard.Add(characteristic);
                    Assert.False(interval.IsCompleted);
                    continue;
                default:
                    Notify(CharacteristicCalled(characteristic), Convert.FromHexString(payload));
                    break;
            }
        }

        SegmentMeasurement measurement = await interval.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(["rest", "rest started", "end of rest"], heard);
        Assert.Equal(Distance.FromMeters(300), measurement.Distance);
        Assert.Equal(TimeSpan.FromSeconds(65.5), measurement.ElapsedTime);
        Assert.Equal(32, measurement.Details.StrokeCount);
    }

    [Fact]
    public async Task AfterARest_TheNextIntervalIsNotShownUntilThePm5SendsTheOneThatEnded()
    {
        await using Pm5ErgConnection connection = await StartConnectionWithSplitsAsync();
        ThePm5TakesTheLastFrameAs(Pm5WorkoutType.VariableInterval);
        await connection.ProgramSegmentsAsync(ThreeHundredsWithARest(), CancellationToken.None);
        await WaitForReadinessAsync(connection, ErgReadiness.Ready);
        foreach ((string characteristic, string payload) in s_endOfAnIntervalAndItsRest.TakeWhile(message => message.Characteristic != "0037"))
        {
            if (payload.Length > 0)
            {
                Notify(CharacteristicCalled(characteristic), Convert.FromHexString(payload));
            }
        }

        List<ErgSample> samples = await SamplesSoFarAsync(connection);

        Assert.DoesNotContain(samples, sample => sample.StrokeCount == 0);
        Assert.Equal(TimeSpan.FromSeconds(65.31), samples[^1].ElapsedTime);
    }

    [Fact]
    public async Task WhenThePm5NeverSendsTheIntervalAfterARest_TheNextOneIsShownAfterAMoment()
    {
        await using Pm5ErgConnection connection = await StartConnectionWithSplitsAsync();
        ThePm5TakesTheLastFrameAs(Pm5WorkoutType.VariableInterval);
        await connection.ProgramSegmentsAsync(ThreeHundredsWithARest(), CancellationToken.None);
        await WaitForReadinessAsync(connection, ErgReadiness.Ready);
        Notify(_generalStatus, Pm5Payloads.GeneralStatus(elapsedHundredths: 6500, distanceTenths: 3000, workoutState: (byte)Pm5WorkoutState.IntervalRest, workoutType: (byte)Pm5WorkoutType.VariableInterval));
        Notify(_generalStatus, Pm5Payloads.GeneralStatus(elapsedHundredths: 0, distanceTenths: 0, workoutState: (byte)Pm5WorkoutState.IntervalWorkDistance, workoutType: (byte)Pm5WorkoutType.VariableInterval));
        Notify(_generalStatus, Pm5Payloads.GeneralStatus(elapsedHundredths: 400, distanceTenths: 150, workoutState: (byte)Pm5WorkoutState.IntervalWorkDistance, workoutType: (byte)Pm5WorkoutType.VariableInterval));

        List<ErgSample> samples = await SamplesSoFarAsync(connection);

        Assert.Equal(Distance.FromMeters(15), samples[^1].Distance);
    }

    private static List<ErgInterval> ThreeHundredsWithARest() =>
    [
        new ErgInterval(new DistanceTarget(Distance.FromMeters(300)), TimeSpan.FromMinutes(1)),
        new ErgInterval(new DistanceTarget(Distance.FromMeters(300)), TimeSpan.FromMinutes(1)),
        new ErgInterval(new DistanceTarget(Distance.FromMeters(300))),
    ];

    private Plugin.BLE.Abstractions.Contracts.ICharacteristic CharacteristicCalled(string shortId) => shortId switch
    {
        "0031" => _generalStatus,
        "0032" => _additionalStatus,
        "0033" => _additionalStatus2,
        "0036" => _strokeData,
        "0037" => _split,
        "0038" => _additionalSplit,
        _ => throw new ArgumentOutOfRangeException(nameof(shortId), shortId, "Not a PM5 message of these tests."),
    };
}
