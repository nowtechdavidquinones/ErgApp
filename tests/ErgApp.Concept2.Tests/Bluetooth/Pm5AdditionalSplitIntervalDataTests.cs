using ErgApp.Concept2.Bluetooth;

namespace ErgApp.Concept2.Tests.Bluetooth;

public sealed class Pm5AdditionalSplitIntervalDataTests
{
    [Fact]
    public void Parse_ReadsEveryFieldInTheUnitsOfTheSpecification()
    {
        Pm5AdditionalSplitIntervalData data = Pm5AdditionalSplitIntervalData.Parse(Payload(workHeartRate: 162, restHeartRate: 120));

        Assert.Equal(TimeSpan.FromSeconds(123.45), data.ElapsedTime);
        Assert.Equal(28, data.AverageStrokeRate);
        Assert.Equal(162, data.WorkHeartRate);
        Assert.Equal(120, data.RestHeartRate);
        Assert.Equal(TimeSpan.FromSeconds(107.5), data.AveragePace);
        Assert.Equal(32, data.TotalCalories);
        Assert.Equal(1100, data.AverageCaloriesPerHour);
        Assert.Equal(4.651, data.SpeedMetersPerSecond);
        Assert.Equal(280, data.PowerWatts);
        Assert.Equal(118, data.AverageDragFactor);
        Assert.Equal(3, data.IntervalNumber);
        Assert.Equal(Pm5ErgMachineType.StaticD, data.MachineType);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(255)]
    public void Parse_WithoutHeartRateMonitor_HasNoHeartRateInsteadOfZero(byte heartRate)
    {
        Pm5AdditionalSplitIntervalData data = Pm5AdditionalSplitIntervalData.Parse(Payload(workHeartRate: heartRate, restHeartRate: heartRate));

        Assert.Null(data.WorkHeartRate);
        Assert.Null(data.RestHeartRate);
    }

    [Fact]
    public void Parse_WithoutTheMachineTypeByte_StillReadsTheRest()
    {
        Pm5AdditionalSplitIntervalData data = Pm5AdditionalSplitIntervalData.Parse(Payload(162, 120).AsSpan(0, 18));

        Assert.Null(data.MachineType);
        Assert.Equal(3, data.IntervalNumber);
    }

    private static byte[] Payload(byte workHeartRate, byte restHeartRate)
    {
        return
        [
            0x39, 0x30, 0x00, // elapsed 123.45 s
            28,               // average stroke rate
            workHeartRate,
            restHeartRate,
            0x33, 0x04,       // average pace 107.5 s (0.1 s)
            0x20, 0x00,       // calories 32
            0x4C, 0x04,       // 1100 cal/h
            0x2B, 0x12,       // 4.651 m/s
            0x18, 0x01,       // 280 W
            118,              // drag factor
            3,                // interval number
            (byte)Pm5ErgMachineType.StaticD,
        ];
    }
}
