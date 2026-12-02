using System.IO.Compression;

namespace ErgApp.Contracts.V1.Results;

/// <summary>A moment of a segment on a machine, about once a second: time, meters so far and what the monitor said.</summary>
/// <param name="Tenths">Tenths of a second since the segment started.</param>
/// <param name="Meters">Meters so far, as the monitor counts them.</param>
/// <param name="HeartRate">Beats a minute; 0 without a strap.</param>
public readonly record struct StrokeTracePoint(int Tenths, int Meters, int Watts, int StrokeRate, int HeartRate);

/// <summary>
/// The trace of a segment as it travels and is kept: the points one after the other as differences, packed into small
/// numbers and compressed, then in Base64 — a 30-minute piece takes a few kilobytes. Reading it back is bounded in every
/// way (size, number of points, values), so a crafted trace cannot exhaust the server.
/// </summary>
public static class StrokeTraces
{
    public const int MostPoints = 10_000;
    public const int LargestEncodedLength = 120_000;
    private const int LargestUnpackedBytes = MostPoints * 20;
    private const byte Version = 1;

    public static string Encode(IReadOnlyList<StrokeTracePoint> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        using MemoryStream packed = new();
        using (DeflateStream deflate = new(packed, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            deflate.WriteByte(Version);
            int count = Math.Min(points.Count, MostPoints);
            WriteNumber(deflate, (uint)count);
            StrokeTracePoint previous = default;
            for (int index = 0; index < count; index++)
            {
                StrokeTracePoint point = points[index];
                WriteNumber(deflate, (uint)Math.Max(point.Tenths - previous.Tenths, 0));
                WriteNumber(deflate, ZigZag(point.Meters - previous.Meters));
                WriteNumber(deflate, (uint)Math.Max(point.Watts, 0));
                WriteNumber(deflate, (uint)Math.Max(point.StrokeRate, 0));
                WriteNumber(deflate, (uint)Math.Max(point.HeartRate, 0));
                previous = point;
            }
        }

        return Convert.ToBase64String(packed.ToArray());
    }

    /// <summary>The points of a trace, or false when it is not one (or breaks a limit).</summary>
    public static bool TryDecode(string? encoded, out IReadOnlyList<StrokeTracePoint> points)
    {
        points = [];
        if (string.IsNullOrEmpty(encoded) || encoded.Length > LargestEncodedLength)
        {
            return false;
        }

        try
        {
            byte[] packed = Convert.FromBase64String(encoded);
            using DeflateStream deflate = new(new MemoryStream(packed), CompressionMode.Decompress);
            using MemoryStream unpacked = new();
            byte[] buffer = new byte[4096];
            int read;
            while ((read = deflate.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (unpacked.Length + read > LargestUnpackedBytes)
                {
                    return false;
                }

                unpacked.Write(buffer, 0, read);
            }

            ReadOnlySpan<byte> bytes = unpacked.GetBuffer().AsSpan(0, (int)unpacked.Length);
            int position = 0;
            if (bytes.Length == 0 || bytes[position++] != Version || !TryReadNumber(bytes, ref position, out uint count) || count > MostPoints)
            {
                return false;
            }

            List<StrokeTracePoint> decoded = new((int)count);
            long tenths = 0;
            long meters = 0;
            for (int index = 0; index < count; index++)
            {
                if (!TryReadNumber(bytes, ref position, out uint step) || !TryReadNumber(bytes, ref position, out uint moved)
                    || !TryReadNumber(bytes, ref position, out uint watts) || !TryReadNumber(bytes, ref position, out uint rate)
                    || !TryReadNumber(bytes, ref position, out uint heart))
                {
                    return false;
                }

                tenths += step;
                meters += UnZigZag(moved);
                if (tenths > 360_000 || meters is < 0 or > 1_000_000 || watts > 3_000 || rate > 300 || heart > 260)
                {
                    return false;
                }

                decoded.Add(new StrokeTracePoint((int)tenths, (int)meters, (int)watts, (int)rate, (int)heart));
            }

            points = decoded;
            return position == bytes.Length;
        }
        catch (Exception exception) when (exception is FormatException or InvalidDataException)
        {
            return false;
        }
    }

    private static uint ZigZag(int value) => (uint)((value << 1) ^ (value >> 31));

    private static int UnZigZag(uint value) => (int)(value >> 1) ^ -(int)(value & 1);

    private static void WriteNumber(Stream stream, uint value)
    {
        while (value >= 0x80)
        {
            stream.WriteByte((byte)(value | 0x80));
            value >>= 7;
        }

        stream.WriteByte((byte)value);
    }

    private static bool TryReadNumber(ReadOnlySpan<byte> bytes, ref int position, out uint value)
    {
        value = 0;
        for (int shift = 0; shift < 35; shift += 7)
        {
            if (position >= bytes.Length)
            {
                return false;
            }

            byte next = bytes[position++];
            value |= (uint)(next & 0x7F) << shift;
            if ((next & 0x80) == 0)
            {
                return true;
            }
        }

        return false;
    }
}
