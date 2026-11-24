using System.Buffers.Binary;

namespace ErgApp.Concept2.Bluetooth;

internal ref struct Pm5PayloadReader
{
    private readonly ReadOnlySpan<byte> _payload;
    private int _position;

    public Pm5PayloadReader(ReadOnlySpan<byte> payload, int minimumLength, string messageName)
    {
        if (payload.Length < minimumLength)
        {
            throw new Pm5ProtocolException($"{messageName} needs {minimumLength} bytes but received {payload.Length}.");
        }

        _payload = payload;
        _position = 0;
    }

    public byte ReadByte()
    {
        return Take(1)[0];
    }

    public ushort ReadUInt16()
    {
        return BinaryPrimitives.ReadUInt16LittleEndian(Take(2));
    }

    public int ReadUInt24()
    {
        ReadOnlySpan<byte> bytes = Take(3);
        return bytes[0] | (bytes[1] << 8) | (bytes[2] << 16);
    }

    public void Skip(int byteCount)
    {
        Take(byteCount);
    }

    private ReadOnlySpan<byte> Take(int byteCount)
    {
        if (_position + byteCount > _payload.Length)
        {
            throw new Pm5ProtocolException($"Tried to read past the end of a {_payload.Length}-byte message.");
        }

        ReadOnlySpan<byte> bytes = _payload.Slice(_position, byteCount);
        _position += byteCount;
        return bytes;
    }
}
