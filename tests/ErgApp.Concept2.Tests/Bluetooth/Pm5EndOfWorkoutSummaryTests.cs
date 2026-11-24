using ErgApp.Concept2.Bluetooth;

namespace ErgApp.Concept2.Tests.Bluetooth;

public sealed class Pm5EndOfWorkoutSummaryTests
{
    [Fact]
    public void Parse_ReadsEveryField()
    {
        Pm5EndOfWorkoutSummary summary = Pm5EndOfWorkoutSummary.Parse(Payload(heartRates: [171, 158, 120, 176], recoveryHeartRate: 110));

        Assert.Equal(TimeSpan.FromMinutes(8), summary.ElapsedTime);
        Assert.Equal(2000, summary.DistanceMeters);
        Assert.Equal(26, summary.AverageStrokeRate);
        Assert.Equal(171, summary.EndingHeartRate);
        Assert.Equal(158, summary.AverageHeartRate);
        Assert.Equal(120, summary.MinimumHeartRate);
        Assert.Equal(176, summary.MaximumHeartRate);
        Assert.Equal(118, summary.AverageDragFactor);
        Assert.Equal(110, summary.RecoveryHeartRate);
        Assert.Equal(TimeSpan.FromMinutes(2), summary.AveragePace);
    }

    [Theory]
    [InlineData((byte)0)]
    [InlineData((byte)255)]
    public void Parse_WithoutHeartRateMonitor_HasNoHeartRates(byte noHeartRate)
    {
        Pm5EndOfWorkoutSummary summary = Pm5EndOfWorkoutSummary.Parse(
            Payload(heartRates: [noHeartRate, noHeartRate, noHeartRate, noHeartRate], recoveryHeartRate: noHeartRate));

        Assert.Null(summary.EndingHeartRate);
        Assert.Null(summary.AverageHeartRate);
        Assert.Null(summary.MinimumHeartRate);
        Assert.Null(summary.MaximumHeartRate);
        Assert.Null(summary.RecoveryHeartRate);
    }

    [Fact]
    public void Parse_WithTruncatedMessage_Throws()
    {
        byte[] payload = Payload(heartRates: [0, 0, 0, 0], recoveryHeartRate: 0);

        Assert.Throws<Pm5ProtocolException>(() => Pm5EndOfWorkoutSummary.Parse(payload.AsSpan(0, 19)));
    }

    private static byte[] Payload(byte[] heartRates, byte recoveryHeartRate)
    {
        return
        [
            0x00, 0x00, 0x00, 0x00,
            0x80, 0xBB, 0x00,
            0x20, 0x4E, 0x00,
            26,
            .. heartRates,
            118,
            recoveryHeartRate,
            0x01,
            0xB0, 0x04,
        ];
    }
}
