using ErgApp.Concept2.Bluetooth;

namespace ErgApp.Concept2.Tests.Bluetooth;

public sealed class Pm5SampleRateTests
{
    [Theory]
    [InlineData(Pm5SampleRate.EverySecond, 0)]
    [InlineData(Pm5SampleRate.EveryHalfSecond, 1)]
    [InlineData(Pm5SampleRate.EveryQuarterSecond, 2)]
    [InlineData(Pm5SampleRate.EveryTenthOfSecond, 3)]
    public void Value_IsWhatThePerformanceMonitorExpects(Pm5SampleRate sampleRate, byte expected)
    {
        Assert.Equal(expected, (byte)sampleRate);
    }

    [Fact]
    public void SampleRateUuid_MatchesTheInterfaceDefinition()
    {
        Assert.Equal(Guid.Parse("CE060034-43E5-11E4-916C-0800200C9A66"), Pm5Uuids.SampleRate);
    }
}
