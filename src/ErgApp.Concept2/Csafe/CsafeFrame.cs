namespace ErgApp.Concept2.Csafe;

public static class CsafeFrame
{
    private const byte StartFlag = 0xF1;
    private const byte StopFlag = 0xF2;
    private const byte StuffingFlag = 0xF3;
    private const byte FirstReservedByte = 0xF0;
    private const byte LastReservedByte = 0xF3;
    private const int MaximumFrameLength = 120;

    public static byte[] Build(ReadOnlySpan<byte> contents)
    {
        if (contents.IsEmpty)
        {
            throw new ArgumentException("A CSAFE frame needs at least one command.", nameof(contents));
        }

        List<byte> frame = new(contents.Length + 4) { StartFlag };
        byte checksum = 0;
        foreach (byte value in contents)
        {
            checksum ^= value;
            AppendStuffed(frame, value);
        }

        AppendStuffed(frame, checksum);
        frame.Add(StopFlag);

        if (frame.Count > MaximumFrameLength)
        {
            throw new ArgumentException($"The frame would be {frame.Count} bytes, above the {MaximumFrameLength}-byte limit.", nameof(contents));
        }

        return [.. frame];
    }

    private static void AppendStuffed(List<byte> frame, byte value)
    {
        if (value is >= FirstReservedByte and <= LastReservedByte)
        {
            frame.Add(StuffingFlag);
            frame.Add((byte)(value - FirstReservedByte));
            return;
        }

        frame.Add(value);
    }
}
