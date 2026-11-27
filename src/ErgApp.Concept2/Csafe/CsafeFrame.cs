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

    /// <summary>Whether these contents, once stuffed and framed, stay within the 120-byte limit of the PM physical link.</summary>
    public static bool Fits(ReadOnlySpan<byte> contents)
    {
        byte checksum = 0;
        int length = 2;
        foreach (byte value in contents)
        {
            checksum ^= value;
            length += StuffedLength(value);
        }

        return length + StuffedLength(checksum) <= MaximumFrameLength;
    }

    /// <summary>
    /// The PM5 receive characteristic takes up to 20 bytes per write, so a longer frame is sent as consecutive pieces;
    /// the PM rebuilds the frame from its start and stop flags.
    /// </summary>
    public static IReadOnlyList<byte[]> Split(byte[] frame, int maximumWriteLength = 20)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumWriteLength);
        return [.. frame.Chunk(maximumWriteLength)];
    }

    /// <summary>Takes the contents out of a frame: removes the flags and the byte stuffing and checks the checksum.</summary>
    public static bool TryOpen(ReadOnlySpan<byte> frame, out byte[] contents)
    {
        contents = [];
        int start = frame.IndexOf(StartFlag);
        if (start < 0)
        {
            return false;
        }

        int stop = frame[(start + 1)..].IndexOf(StopFlag);
        if (stop < 0)
        {
            return false;
        }

        ReadOnlySpan<byte> stuffed = frame.Slice(start + 1, stop);
        List<byte> unstuffed = new(stuffed.Length);
        for (int index = 0; index < stuffed.Length; index++)
        {
            if (stuffed[index] != StuffingFlag)
            {
                unstuffed.Add(stuffed[index]);
                continue;
            }

            if (++index >= stuffed.Length || stuffed[index] > LastReservedByte - FirstReservedByte)
            {
                return false;
            }

            unstuffed.Add((byte)(stuffed[index] + FirstReservedByte));
        }

        if (unstuffed.Count < 2)
        {
            return false;
        }

        byte checksum = 0;
        for (int index = 0; index < unstuffed.Count - 1; index++)
        {
            checksum ^= unstuffed[index];
        }

        if (checksum != unstuffed[^1])
        {
            return false;
        }

        contents = [.. unstuffed.Take(unstuffed.Count - 1)];
        return true;
    }

    private static int StuffedLength(byte value) => value is >= FirstReservedByte and <= LastReservedByte ? 2 : 1;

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
