using NSubstitute;

using Plugin.BLE.Abstractions.Contracts;

namespace ErgApp.Infrastructure.Tests.Bluetooth;

internal static class Pm5Writes
{
    public static byte[][] To(ICharacteristic control)
    {
        return [.. control.ReceivedCalls()
            .Where(call => call.GetMethodInfo().Name == nameof(ICharacteristic.WriteAsync))
            .Select(call => (byte[])call.GetArguments()[0]!)];
    }

    public static void AssertSentAsPiecesOfAtMostTwentyBytes(ICharacteristic control, byte[] expectedFrame)
    {
        byte[][] writes = To(control);
        Assert.All(writes, write => Assert.InRange(write.Length, 1, 20));
        Assert.Equal(expectedFrame, WithoutClockFrames(writes.SelectMany(write => write).ToArray()));
    }

    /// <summary>The first program of a connection sets the monitor clock first; most tests do not care about it.</summary>
    public static byte[] WithoutClockFrames(byte[] stream)
    {
        List<byte> kept = [];
        int index = 0;
        while (index < stream.Length)
        {
            int stop = Array.IndexOf(stream, (byte)0xF2, index);
            int end = stop < 0 ? stream.Length : stop + 1;
            bool isClock = end - index > 4 && stream[index] == 0xF1 && stream[index + 1] == 0x76 && stream[index + 2] == 0x09 && stream[index + 3] == 0x22;
            if (!isClock)
            {
                kept.AddRange(stream[index..end]);
            }

            index = end;
        }

        return [.. kept];
    }
}
