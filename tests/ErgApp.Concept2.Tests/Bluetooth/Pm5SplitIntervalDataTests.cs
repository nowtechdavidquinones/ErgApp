using ErgApp.Concept2.Bluetooth;

namespace ErgApp.Concept2.Tests.Bluetooth;

public sealed class Pm5SplitIntervalDataTests
{
    [Fact]
    public void Parse_ReadsEveryFieldInTheUnitsOfTheSpecification()
    {
        byte[] payload =
        [
            0x39, 0x30, 0x00, // elapsed 123.45 s (0.01 s)
            0x88, 0x13, 0x00, // distance 500.0 m (0.1 m)
            0x33, 0x04, 0x00, // interval time 107.5 s (0.1 s)
            0xF4, 0x01, 0x00, // interval distance 500 m
            0x3C, 0x00,       // rest time 60 s
            0x0F, 0x00,       // rest distance 15 m
            0x01,             // interval type: distance
            0x02,             // interval number
        ];

        Pm5SplitIntervalData data = Pm5SplitIntervalData.Parse(payload);

        Assert.Equal(TimeSpan.FromSeconds(123.45), data.ElapsedTime);
        Assert.Equal(500.0, data.DistanceMeters);
        Assert.Equal(TimeSpan.FromSeconds(107.5), data.IntervalTime);
        Assert.Equal(500, data.IntervalDistanceMeters);
        Assert.Equal(TimeSpan.FromSeconds(60), data.IntervalRestTime);
        Assert.Equal(15, data.IntervalRestDistanceMeters);
        Assert.Equal(1, data.IntervalType);
        Assert.Equal(2, data.IntervalNumber);
    }

    [Fact]
    public void Parse_TooShort_Throws()
    {
        Assert.Throws<Pm5ProtocolException>(() => Pm5SplitIntervalData.Parse(new byte[17]));
    }
}
