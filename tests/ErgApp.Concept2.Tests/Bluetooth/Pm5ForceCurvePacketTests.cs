using ErgApp.Concept2.Bluetooth;

namespace ErgApp.Concept2.Tests.Bluetooth;

public sealed class Pm5ForceCurvePacketTests
{
    [Fact]
    public void AMessage_SaysHowManyMessagesTheCurveTakes_ItsSequence_AndItsPoints()
    {
        Pm5ForceCurvePacket packet = Pm5ForceCurvePacket.Parse([0x23, 7, 10, 0, 0x2C, 0x01, 200, 0]);

        Assert.Equal((2, 7), (packet.MessagesInCurve, packet.Sequence));
        Assert.Equal([10, 300, 200], packet.Points);
    }

    [Fact]
    public void AMessageShorterThanItsPoints_IsRefused()
        => Assert.Throws<Pm5ProtocolException>(() => Pm5ForceCurvePacket.Parse([0x23, 7, 10, 0]));

    [Fact]
    public void TheCurve_IsWholeWhenAllItsMessagesCameInOrder_AndAGapDropsIt()
    {
        Pm5ForceCurveAssembler assembler = new();

        IReadOnlyList<int>? half = assembler.Add(new Pm5ForceCurvePacket(2, 40, [5, 90, 160]));
        IReadOnlyList<int>? whole = assembler.Add(new Pm5ForceCurvePacket(2, 41, [120, 40, 3]));
        assembler.Add(new Pm5ForceCurvePacket(2, 42, [6, 100, 170]));
        IReadOnlyList<int>? afterGap = assembler.Add(new Pm5ForceCurvePacket(2, 44, [130, 45, 4]));
        IReadOnlyList<int>? next = assembler.Add(new Pm5ForceCurvePacket(2, 45, [7, 3]));

        Assert.Null(half);
        Assert.Equal([5, 90, 160, 120, 40, 3], whole);
        Assert.Null(afterGap);
        Assert.Equal([130, 45, 4, 7, 3], next);
    }
}
