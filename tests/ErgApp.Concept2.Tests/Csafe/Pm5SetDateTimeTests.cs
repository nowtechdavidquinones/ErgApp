using ErgApp.Concept2.Csafe;

namespace ErgApp.Concept2.Tests.Csafe;

public sealed class Pm5SetDateTimeTests
{
    [Fact]
    public void SetDateTime_AnAfternoonTime_UsesTwelveHourClockMeridiemAndTheYearMostSignificantByteFirst()
    {
        Assert.True(CsafeFrame.TryOpen(Pm5WorkoutProgram.SetDateTime(new DateTime(2026, 11, 26, 18, 5, 0)), out byte[] contents));

        Assert.Equal(new byte[] { 0x76, 9, 0x22, 7, 6, 5, 1, 11, 26, 0x07, 0xEA }, contents);
    }

    [Theory]
    [InlineData(0, 12, 0)]
    [InlineData(11, 11, 0)]
    [InlineData(12, 12, 1)]
    [InlineData(23, 11, 1)]
    public void SetDateTime_MidnightAndNoon_AreTwelveWithTheirMeridiem(int hour, byte expectedHour, byte expectedMeridiem)
    {
        Assert.True(CsafeFrame.TryOpen(Pm5WorkoutProgram.SetDateTime(new DateTime(2026, 1, 1, hour, 0, 0)), out byte[] contents));

        Assert.Equal(expectedHour, contents[4]);
        Assert.Equal(expectedMeridiem, contents[6]);
    }

    [Fact]
    public void MainScreen_IsTheWorkoutScreenStateGoToMainScreen()
    {
        Assert.True(CsafeFrame.TryOpen(Pm5WorkoutProgram.MainScreen(), out byte[] contents));

        Assert.Equal(new byte[] { 0x76, 4, 0x13, 2, 1, 6 }, contents);
    }
}
