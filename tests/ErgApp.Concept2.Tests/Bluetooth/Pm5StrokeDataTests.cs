using ErgApp.Concept2.Bluetooth;

namespace ErgApp.Concept2.Tests.Bluetooth;

public sealed class Pm5StrokeDataTests
{
    private static readonly byte[] s_payload =
    [
        0x39, 0x30, 0x00,
        0xFF, 0xFF, 0xFF,
        0x8E,
        0x55,
        0xA0, 0x00,
        0xFF, 0xFF,
        0x9D, 0x08,
        0x14, 0x05,
        0x94, 0x11,
        0x2A, 0x00,
    ];

    [Fact]
    public void Parse_ReadsTheDriveItsForceAndItsWork()
    {
        Pm5StrokeData stroke = Pm5StrokeData.Parse(s_payload);

        Assert.Equal(TimeSpan.FromSeconds(123.45), stroke.ElapsedTime);
        Assert.Equal(1.42, stroke.DriveLengthMeters, precision: 6);
        Assert.Equal(TimeSpan.FromSeconds(0.85), stroke.DriveTime);
        Assert.Equal(TimeSpan.FromSeconds(1.6), stroke.RecoveryTime);
        Assert.Equal(220.5, stroke.PeakDriveForcePounds, precision: 6);
        Assert.Equal(130.0, stroke.AverageDriveForcePounds, precision: 6);
        Assert.Equal(450.0, stroke.WorkPerStrokeJoules, precision: 6);
        Assert.Equal(42, stroke.StrokeCount);
    }

    [Fact]
    public void Parse_RefusesAMessageTooShort()
        => Assert.Throws<Pm5ProtocolException>(() => Pm5StrokeData.Parse(s_payload.AsSpan(0, 19)));
}
