namespace ErgApp.Concept2.Bluetooth;

/// <summary>
/// One message of the PM5's force curve (0x003D). After each drive the PM5 sends the curve of that drive in a few
/// messages: the first byte says how many messages the curve takes (high nibble) and how many 16-bit points this one
/// holds (low nibble, up to nine), the second is a running sequence number, then the points, low byte first.
/// </summary>
public sealed record Pm5ForceCurvePacket(int MessagesInCurve, int Sequence, IReadOnlyList<int> Points)
{
    private const int HeaderLength = 2;
    private const int MostPoints = 9;

    public static Pm5ForceCurvePacket Parse(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < HeaderLength)
        {
            throw new Pm5ProtocolException($"Force curve data needs {HeaderLength} bytes and has {payload.Length}.");
        }

        int messages = payload[0] >> 4;
        int count = payload[0] & 0x0F;
        if (count > MostPoints || payload.Length < HeaderLength + (2 * count))
        {
            throw new Pm5ProtocolException($"Force curve data says {count} points and has {payload.Length} bytes.");
        }

        int[] points = new int[count];
        for (int index = 0; index < count; index++)
        {
            int at = HeaderLength + (2 * index);
            points[index] = payload[at] | (payload[at + 1] << 8);
        }

        return new Pm5ForceCurvePacket(messages, payload[1], points);
    }
}

/// <summary>
/// Puts the messages of each drive's force curve back together. A curve is whole when as many messages as its first one
/// announced have come in order; a gap in the sequence drops the curve in progress, so a stroke with a lost message
/// simply has no curve rather than a wrong one.
/// </summary>
public sealed class Pm5ForceCurveAssembler
{
    private readonly List<int> _points = [];
    private int _expected;
    private int _received;
    private int _lastSequence = -1;

    /// <summary>The whole curve when this message completes it; otherwise none.</summary>
    public IReadOnlyList<int>? Add(Pm5ForceCurvePacket packet)
    {
        ArgumentNullException.ThrowIfNull(packet);
        bool continues = _received > 0 && packet.MessagesInCurve == _expected && packet.Sequence == ((_lastSequence + 1) & 0xFF);
        if (!continues)
        {
            _points.Clear();
            _received = 0;
            _expected = packet.MessagesInCurve;
        }

        _lastSequence = packet.Sequence;
        if (_expected == 0)
        {
            return null;
        }

        _points.AddRange(packet.Points);
        _received++;
        if (_received < _expected)
        {
            return null;
        }

        int[] curve = [.. _points];
        _points.Clear();
        _received = 0;
        return curve;
    }
}
