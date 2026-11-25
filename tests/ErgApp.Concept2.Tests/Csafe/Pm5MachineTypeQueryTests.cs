using ErgApp.Concept2.Csafe;

namespace ErgApp.Concept2.Tests.Csafe;

public sealed class Pm5MachineTypeQueryTests
{
    [Fact]
    public void Request_AsksForTheMachineTypeInsideTheGetConfigurationWrapper()
    {
        Assert.Equal(new byte[] { 0xF1, 0x7E, 0x01, 0xED, 0x92, 0xF2 }, Pm5MachineTypeQuery.Request());
    }

    [Fact]
    public void TryReadAnswer_FromAWrappedAnswer_GivesTheMachineType()
    {
        byte[] frame = CsafeFrame.Build([0x81, 0x7E, 0x03, 0xED, 0x01, 0xC0]);

        Assert.True(CsafeFrame.TryOpen(frame, out byte[] contents));
        Assert.True(Pm5MachineTypeQuery.TryReadAnswer(contents, out byte machineType));
        Assert.Equal(0xC0, machineType);
    }

    [Fact]
    public void TryReadAnswer_FromAnUnwrappedAnswer_GivesTheMachineType()
    {
        Assert.True(Pm5MachineTypeQuery.TryReadAnswer([0x01, 0xED, 0x01, 0x80], out byte machineType));
        Assert.Equal(0x80, machineType);
    }

    [Fact]
    public void TryReadAnswer_FromAnAnswerToAnotherCommand_FindsNothing()
    {
        Assert.False(Pm5MachineTypeQuery.TryReadAnswer([0x01, 0x7E, 0x03, 0x80, 0x01, 0x05], out _));
    }

    [Fact]
    public void TryReadAnswer_FromATruncatedAnswer_FindsNothing()
    {
        Assert.False(Pm5MachineTypeQuery.TryReadAnswer([0x01, 0x7E, 0x05, 0xED, 0x01], out _));
    }
}
