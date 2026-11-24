using ErgApp.Concept2.Bluetooth;

namespace ErgApp.Concept2.Tests.Bluetooth;

public sealed class Pm5UuidsTests
{
    [Fact]
    public void For_BuildsTheUuidFromTheConcept2Base()
    {
        Assert.Equal(Guid.Parse("CE060031-43E5-11E4-916C-0800200C9A66"), Pm5Uuids.For(0x0031));
    }

    [Fact]
    public void RowingService_MatchesTheInterfaceDefinition()
    {
        Assert.Equal(Guid.Parse("CE060030-43E5-11E4-916C-0800200C9A66"), Pm5Uuids.RowingService);
    }

    [Fact]
    public void StatusCharacteristics_MatchTheInterfaceDefinition()
    {
        Assert.Equal(Guid.Parse("CE060031-43E5-11E4-916C-0800200C9A66"), Pm5Uuids.GeneralStatus);
        Assert.Equal(Guid.Parse("CE060032-43E5-11E4-916C-0800200C9A66"), Pm5Uuids.AdditionalStatus);
        Assert.Equal(Guid.Parse("CE060033-43E5-11E4-916C-0800200C9A66"), Pm5Uuids.AdditionalStatus2);
        Assert.Equal(Guid.Parse("CE060039-43E5-11E4-916C-0800200C9A66"), Pm5Uuids.EndOfWorkoutSummary);
    }

    [Fact]
    public void ControlService_MatchesTheInterfaceDefinition()
    {
        Assert.Equal(Guid.Parse("CE060020-43E5-11E4-916C-0800200C9A66"), Pm5Uuids.ControlService);
        Assert.Equal(Guid.Parse("CE060021-43E5-11E4-916C-0800200C9A66"), Pm5Uuids.ControlReceive);
        Assert.Equal(Guid.Parse("CE060022-43E5-11E4-916C-0800200C9A66"), Pm5Uuids.ControlTransmit);
    }
}
