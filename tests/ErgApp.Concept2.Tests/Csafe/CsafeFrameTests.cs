using ErgApp.Concept2.Csafe;

namespace ErgApp.Concept2.Tests.Csafe;

public sealed class CsafeFrameTests
{
    [Fact]
    public void Build_WrapsTheContentsWithFlagsAndXorChecksum()
    {
        byte[] frame = CsafeFrame.Build([0x01, 0x02, 0x04]);

        Assert.Equal([0xF1, 0x01, 0x02, 0x04, 0x07, 0xF2], frame);
    }

    [Theory]
    [InlineData((byte)0xF0, (byte)0x00)]
    [InlineData((byte)0xF1, (byte)0x01)]
    [InlineData((byte)0xF2, (byte)0x02)]
    [InlineData((byte)0xF3, (byte)0x03)]
    public void Build_StuffsTheReservedBytes(byte reserved, byte stuffedValue)
    {
        byte[] frame = CsafeFrame.Build([0x10, reserved]);

        Assert.Equal(0xF3, frame[2]);
        Assert.Equal(stuffedValue, frame[3]);
        Assert.Equal(0xF2, frame[^1]);
    }

    [Fact]
    public void Build_StuffsTheChecksumToo()
    {
        byte[] frame = CsafeFrame.Build([0xF0 ^ 0x01, 0x01]);

        Assert.Equal([0xF1, 0xF3, 0x01, 0x01, 0xF3, 0x00, 0xF2], frame);
    }

    [Fact]
    public void Build_WithoutContents_Throws()
    {
        Assert.Throws<ArgumentException>(() => CsafeFrame.Build([]));
    }

    [Fact]
    public void Build_AboveTheMaximumFrameSize_Throws()
    {
        byte[] contents = new byte[60];
        Array.Fill(contents, (byte)0xF1);

        Assert.Throws<ArgumentException>(() => CsafeFrame.Build(contents));
    }
}
