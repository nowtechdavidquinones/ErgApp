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
        Assert.Equal(expectedFrame, writes.SelectMany(write => write).ToArray());
    }
}
