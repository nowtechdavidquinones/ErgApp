using ErgApp.Concept2.Csafe;

namespace ErgApp.Concept2.Tests.Csafe;

public sealed class Pm5WorkoutProgramTests
{
    [Fact]
    public void FixedDistance_MatchesTheOfficialExampleFrame()
    {
        byte[] officialExample =
        [
            0xF1, 0x76, 0x18, 0x01, 0x01, 0x03, 0x03, 0x05, 0x80, 0x00, 0x00, 0x07, 0xD0,
            0x05, 0x05, 0x80, 0x00, 0x00, 0x01, 0x90, 0x14, 0x01, 0x01, 0x13, 0x02, 0x01, 0x01, 0x28, 0xF2,
        ];

        Assert.Equal(officialExample, Pm5WorkoutProgram.FixedDistance(meters: 2000, splitMeters: 400));
    }

    [Fact]
    public void FixedTime_MatchesTheOfficialExampleFrame()
    {
        byte[] officialExample =
        [
            0xF1, 0x76, 0x18, 0x01, 0x01, 0x05, 0x03, 0x05, 0x00, 0x00, 0x01, 0xD4, 0xC0,
            0x05, 0x05, 0x00, 0x00, 0x00, 0x5D, 0xC0, 0x14, 0x01, 0x01, 0x13, 0x02, 0x01, 0x01, 0xE0, 0xF2,
        ];

        Assert.Equal(officialExample, Pm5WorkoutProgram.FixedTime(TimeSpan.FromMinutes(20), TimeSpan.FromMinutes(4)));
    }

    [Fact]
    public void FixedCalories_MatchesTheOfficialExampleFrame()
    {
        byte[] officialExample =
        [
            0xF1, 0x76, 0x18, 0x01, 0x01, 0x0A, 0x03, 0x05, 0x40, 0x00, 0x00, 0x00, 0x64,
            0x05, 0x05, 0x40, 0x00, 0x00, 0x00, 0x14, 0x14, 0x01, 0x01, 0x13, 0x02, 0x01, 0x01, 0x17, 0xF2,
        ];

        Assert.Equal(officialExample, Pm5WorkoutProgram.FixedCalories(calories: 100, splitCalories: 20));
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(50, 0)]
    [InlineData(50, 60)]
    public void FixedCalories_WithInvalidValues_Throws(int calories, int splitCalories)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Pm5WorkoutProgram.FixedCalories(calories, splitCalories));
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(500, 0)]
    [InlineData(500, 600)]
    public void FixedDistance_WithInvalidValues_Throws(int meters, int splitMeters)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Pm5WorkoutProgram.FixedDistance(meters, splitMeters));
    }

    [Fact]
    public void FixedTime_WithASplitLongerThanTheWorkout_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Pm5WorkoutProgram.FixedTime(TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(2)));
    }

    [Fact]
    public void FixedTime_WithZeroDuration_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Pm5WorkoutProgram.FixedTime(TimeSpan.Zero, TimeSpan.FromSeconds(30)));
    }

    [Fact]
    public void Terminate_SetsTheWorkoutScreenToTerminate()
    {
        byte[] expected = [0xF1, 0x76, 0x04, 0x13, 0x02, 0x01, 0x02, 0x76 ^ 0x04 ^ 0x13 ^ 0x02 ^ 0x01 ^ 0x02, 0xF2];

        Assert.Equal(expected, Pm5WorkoutProgram.Terminate());
    }
}
