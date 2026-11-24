using ErgApp.Concept2.Bluetooth;

namespace ErgApp.Concept2.Tests.Bluetooth;

public sealed class Pm5GeneralStatusTests
{
    private static readonly byte[] s_rowingTwoThousandMeters =
    [
        0x39, 0x30, 0x00,
        0x8D, 0x13, 0x00,
        0x01,
        0xFF,
        0x01,
        0x01,
        0x02,
        0xD0, 0x07, 0x00,
        0xD0, 0x07, 0x00,
        0x80,
        0x78,
    ];

    [Fact]
    public void Parse_ReadsElapsedTimeInHundredthsOfSecond()
    {
        Pm5GeneralStatus status = Pm5GeneralStatus.Parse(s_rowingTwoThousandMeters);

        Assert.Equal(TimeSpan.FromSeconds(123.45), status.ElapsedTime);
    }

    [Fact]
    public void Parse_ReadsDistanceInTenthsOfMeter()
    {
        Pm5GeneralStatus status = Pm5GeneralStatus.Parse(s_rowingTwoThousandMeters);

        Assert.Equal(500.5, status.DistanceMeters);
    }

    [Fact]
    public void Parse_ReadsStatesTotalDistanceAndDragFactor()
    {
        Pm5GeneralStatus status = Pm5GeneralStatus.Parse(s_rowingTwoThousandMeters);

        Assert.Equal(Pm5WorkoutState.WorkoutRow, status.WorkoutState);
        Assert.Equal(Pm5RowingState.Active, status.RowingState);
        Assert.Equal(Pm5StrokeState.Driving, status.StrokeState);
        Assert.Equal(2000, status.TotalWorkDistanceMeters);
        Assert.Equal(120, status.DragFactor);
    }

    [Fact]
    public void Parse_WithTruncatedMessage_Throws()
    {
        Assert.Throws<Pm5ProtocolException>(() => Pm5GeneralStatus.Parse(s_rowingTwoThousandMeters.AsSpan(0, 18)));
    }

    [Fact]
    public void Parse_WithExtraTrailingBytes_IgnoresThem()
    {
        byte[] longer = [.. s_rowingTwoThousandMeters, 0xAA];

        Assert.Equal(Pm5GeneralStatus.Parse(s_rowingTwoThousandMeters), Pm5GeneralStatus.Parse(longer));
    }
}
