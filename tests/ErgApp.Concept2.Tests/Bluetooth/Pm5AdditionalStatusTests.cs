using ErgApp.Concept2.Bluetooth;

namespace ErgApp.Concept2.Tests.Bluetooth;

public sealed class Pm5AdditionalStatusTests
{
    [Fact]
    public void Parse_ReadsEveryField()
    {
        Pm5AdditionalStatus status = Pm5AdditionalStatus.Parse(Payload(heartRate: 152));

        Assert.Equal(TimeSpan.FromSeconds(123.45), status.ElapsedTime);
        Assert.Equal(4.167, status.SpeedMetersPerSecond);
        Assert.Equal(28, status.StrokeRate);
        Assert.Equal(152, status.HeartRate);
        Assert.Equal(TimeSpan.FromSeconds(119.5), status.CurrentPace);
        Assert.Equal(TimeSpan.FromSeconds(121), status.AveragePace);
        Assert.Equal(15, status.RestDistanceMeters);
        Assert.Equal(TimeSpan.FromSeconds(60), status.RestTime);
        Assert.Equal(Pm5ErgMachineType.StaticD, status.MachineType);
    }

    [Fact]
    public void Parse_WithoutHeartRateMonitor_HasNoHeartRate()
    {
        Pm5AdditionalStatus status = Pm5AdditionalStatus.Parse(Payload(heartRate: 255));

        Assert.Null(status.HeartRate);
    }

    [Fact]
    public void Parse_ReadsTheMachineType()
    {
        byte[] payload = Payload(heartRate: 255);
        payload[16] = (byte)Pm5ErgMachineType.StaticSki;

        Assert.Equal(Pm5MachineFamily.SkiErg, Pm5AdditionalStatus.Parse(payload).MachineType?.Family());
    }

    [Fact]
    public void Parse_FromAPm5ThatSendsSixteenBytes_ReadsEverythingButTheMachineType()
    {
        Pm5AdditionalStatus status = Pm5AdditionalStatus.Parse(Payload(heartRate: 152).AsSpan(0, 16));

        Assert.Equal(28, status.StrokeRate);
        Assert.Equal(TimeSpan.FromSeconds(60), status.RestTime);
        Assert.Null(status.MachineType);
    }

    [Fact]
    public void Parse_WithTruncatedMessage_Throws()
    {
        Assert.Throws<Pm5ProtocolException>(() => Pm5AdditionalStatus.Parse(Payload(heartRate: 255).AsSpan(0, 15)));
    }

    private static byte[] Payload(byte heartRate)
    {
        return
        [
            0x39, 0x30, 0x00,
            0x47, 0x10,
            28,
            heartRate,
            0xAE, 0x2E,
            0x44, 0x2F,
            0x0F, 0x00,
            0x70, 0x17, 0x00,
            (byte)Pm5ErgMachineType.StaticD,
        ];
    }

    [Fact]
    public void Parse_WithAHeartRateOfZero_HasNoHeartRateLikeWithTheInvalidValue()
    {
        Assert.Null(Pm5AdditionalStatus.Parse(Payload(heartRate: 0)).HeartRate);
    }
}
