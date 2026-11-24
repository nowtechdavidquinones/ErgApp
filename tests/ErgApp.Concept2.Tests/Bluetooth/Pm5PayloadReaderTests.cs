using ErgApp.Concept2.Bluetooth;

namespace ErgApp.Concept2.Tests.Bluetooth;

public sealed class Pm5PayloadReaderTests
{
    [Fact]
    public void Constructor_WithShorterPayload_Throws()
    {
        byte[] payload = [0x01, 0x02];

        Pm5ProtocolException exception = Assert.Throws<Pm5ProtocolException>(() => new Pm5PayloadReader(payload, 3, "Test message"));

        Assert.Contains("Test message", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ReadValues_AreLittleEndianAndAdvance()
    {
        byte[] payload = [0x2A, 0x34, 0x12, 0x56, 0x34, 0x12];
        Pm5PayloadReader reader = new(payload, payload.Length, "Test message");

        Assert.Equal(0x2A, reader.ReadByte());
        Assert.Equal(0x1234, reader.ReadUInt16());
        Assert.Equal(0x123456, reader.ReadUInt24());
    }

    [Fact]
    public void ReadUInt24_WithAllBitsSet_IsTheLargestThreeByteValue()
    {
        byte[] payload = [0xFF, 0xFF, 0xFF];
        Pm5PayloadReader reader = new(payload, payload.Length, "Test message");

        Assert.Equal(16_777_215, reader.ReadUInt24());
    }

    [Fact]
    public void Skip_MovesPastTheIgnoredBytes()
    {
        byte[] payload = [0x00, 0x00, 0x07];
        Pm5PayloadReader reader = new(payload, payload.Length, "Test message");

        reader.Skip(2);

        Assert.Equal(0x07, reader.ReadByte());
    }

    [Fact]
    public void Read_PastTheEnd_Throws()
    {
        byte[] payload = [0x01];

        Assert.Throws<Pm5ProtocolException>(() =>
        {
            Pm5PayloadReader reader = new(payload, 0, "Test message");
            reader.ReadUInt16();
        });
    }
}
