using ErgApp.Concept2.Bluetooth;

namespace ErgApp.Concept2.Tests.Bluetooth;

public sealed class Pm5AdditionalStrokeDataTests
{
    private static readonly byte[] s_olderFirmwarePayload =
    [
        0x39, 0x30, 0x00,
        0xE6, 0x00,
        0x99, 0x99,
        0x2A, 0x00,
        0x00, 0x00, 0x00,
        0x00, 0x00, 0x00,
    ];

    [Fact]
    public void Parse_ReadsElapsedTimePowerAndStrokeCount()
    {
        Pm5AdditionalStrokeData strokeData = Pm5AdditionalStrokeData.Parse(s_olderFirmwarePayload);

        Assert.Equal(TimeSpan.FromSeconds(123.45), strokeData.ElapsedTime);
        Assert.Equal(230, strokeData.StrokePowerWatts);
        Assert.Equal(42, strokeData.StrokeCount);
    }

    [Fact]
    public void Parse_ReadsTheProjectionsInSecondsAndMeters()
    {
        byte[] payload = [.. s_olderFirmwarePayload];
        payload[9] = 0xE0;
        payload[10] = 0x01;
        payload[12] = 0xD0;
        payload[13] = 0x07;

        Pm5AdditionalStrokeData strokeData = Pm5AdditionalStrokeData.Parse(payload);

        Assert.Equal(TimeSpan.FromSeconds(480), strokeData.ProjectedWorkTime);
        Assert.Equal(2000, strokeData.ProjectedWorkDistanceMeters);
        Assert.Equal(0x9999, strokeData.CaloriesPerHour);
    }

    [Fact]
    public void Parse_WithTheLongerNewerFirmwareMessage_ReadsTheSameFields()
    {
        byte[] newerFirmwarePayload = [.. s_olderFirmwarePayload, 0x00, 0x00, 0x00];

        Assert.Equal(Pm5AdditionalStrokeData.Parse(s_olderFirmwarePayload), Pm5AdditionalStrokeData.Parse(newerFirmwarePayload));
    }

    [Fact]
    public void Parse_WithTruncatedMessage_Throws()
    {
        Assert.Throws<Pm5ProtocolException>(() => Pm5AdditionalStrokeData.Parse(s_olderFirmwarePayload.AsSpan(0, 14)));
    }

    [Fact]
    public void AdditionalStrokeDataUuid_MatchesTheInterfaceDefinition()
    {
        Assert.Equal(Guid.Parse("CE060036-43E5-11E4-916C-0800200C9A66"), Pm5Uuids.AdditionalStrokeData);
    }
}
