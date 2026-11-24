using ErgApp.Concept2.Bluetooth;

namespace ErgApp.Concept2.Tests.Bluetooth;

public sealed class Pm5AdditionalStatus2Tests
{
    private static readonly byte[] s_payload =
    [
        0x39, 0x30, 0x00,
        0x02,
        0xD2, 0x00,
        0x2D, 0x00,
        0x44, 0x2F,
        0xC8, 0x00,
        0x99, 0x99,
        0xB0, 0x04, 0x00,
        0xF4, 0x01, 0x00,
    ];

    [Fact]
    public void Parse_ReadsEveryField()
    {
        Pm5AdditionalStatus2 status = Pm5AdditionalStatus2.Parse(s_payload);

        Assert.Equal(TimeSpan.FromSeconds(123.45), status.ElapsedTime);
        Assert.Equal(2, status.IntervalCount);
        Assert.Equal(210, status.AveragePowerWatts);
        Assert.Equal(45, status.TotalCalories);
        Assert.Equal(TimeSpan.FromSeconds(121), status.SplitAveragePace);
        Assert.Equal(200, status.SplitAveragePowerWatts);
        Assert.Equal(TimeSpan.FromSeconds(120), status.LastSplitTime);
        Assert.Equal(500, status.LastSplitDistanceMeters);
    }

    [Fact]
    public void Parse_WithTruncatedMessage_Throws()
    {
        Assert.Throws<Pm5ProtocolException>(() => Pm5AdditionalStatus2.Parse(s_payload.AsSpan(0, 19)));
    }
}
