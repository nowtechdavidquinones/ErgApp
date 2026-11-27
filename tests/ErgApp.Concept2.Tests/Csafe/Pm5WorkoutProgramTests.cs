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
    [Fact]
    public void VariableIntervals_FollowsTheOfficialVariableIntervalExampleWithoutTargetPace()
    {
        // v500m/1:00r, 3:00/0:00r, 1000m/0:00r, 5:00/2:00r as in the specification, which also sets a target pace we do not use.
        IReadOnlyList<byte[]> frames = Pm5WorkoutProgram.VariableIntervals(
        [
            Pm5Interval.OfDistance(500, TimeSpan.FromMinutes(1)),
            Pm5Interval.OfTime(TimeSpan.FromMinutes(3)),
            Pm5Interval.OfDistance(1000),
            Pm5Interval.OfTime(TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(2)),
        ]);

        byte[] commands =
        [
            0x18, 0x01, 0x00, 0x01, 0x01, 0x08, 0x17, 0x01, 0x01, 0x03, 0x05, 0x80, 0x00, 0x00, 0x01, 0xF4, 0x04, 0x02, 0x00, 0x3C, 0x14, 0x01, 0x01,
            0x18, 0x01, 0x01, 0x17, 0x01, 0x00, 0x03, 0x05, 0x00, 0x00, 0x00, 0x46, 0x50, 0x04, 0x02, 0x00, 0x00, 0x14, 0x01, 0x01,
            0x18, 0x01, 0x02, 0x17, 0x01, 0x01, 0x03, 0x05, 0x80, 0x00, 0x00, 0x03, 0xE8, 0x04, 0x02, 0x00, 0x00, 0x14, 0x01, 0x01,
            0x18, 0x01, 0x03, 0x17, 0x01, 0x00, 0x03, 0x05, 0x00, 0x00, 0x00, 0x75, 0x30, 0x04, 0x02, 0x00, 0x78, 0x14, 0x01, 0x01,
            0x13, 0x02, 0x01, 0x01,
        ];
        byte[] frame = Assert.Single(frames);
        Assert.True(CsafeFrame.TryOpen(frame, out byte[] contents));
        Assert.Equal([0x76, (byte)commands.Length, .. commands], contents);
    }

    [Fact]
    public void VariableIntervals_CaloriesUseTheCalorieIntervalTypeAndDuration()
    {
        byte[] frame = Assert.Single(Pm5WorkoutProgram.VariableIntervals([Pm5Interval.OfCalories(15), Pm5Interval.OfCalories(10)]));

        Assert.True(CsafeFrame.TryOpen(frame, out byte[] contents));
        Assert.Equal([0x17, 0x01, 0x06, 0x03, 0x05, 0x40, 0x00, 0x00, 0x00, 0x0F], contents[8..18]);
    }

    [Fact]
    public void VariableIntervals_FiftyIntervals_SplitIntoFramesWithinTheLimitWithoutCuttingCommands()
    {
        Pm5Interval[] intervals = [.. Enumerable.Range(0, 50).Select(index => Pm5Interval.OfDistance(240 + index))];

        IReadOnlyList<byte[]> frames = Pm5WorkoutProgram.VariableIntervals(intervals);

        Assert.True(frames.Count > 1);
        List<byte> allCommands = [];
        foreach (byte[] frame in frames)
        {
            Assert.True(frame.Length <= 120);
            Assert.True(CsafeFrame.TryOpen(frame, out byte[] contents));
            Assert.Equal(0x76, contents[0]);
            Assert.Equal(contents.Length - 2, contents[1]);
            allCommands.AddRange(contents[2..]);
        }

        Assert.Equal(50, CountCommands(allCommands, 0x14));
        Assert.Equal([0x13, 0x02, 0x01, 0x01], allCommands[^4..]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(51)]
    public void VariableIntervals_OutsideOneToFiftyIntervals_Throws(int count)
    {
        Pm5Interval[] intervals = [.. Enumerable.Range(0, count).Select(_ => Pm5Interval.OfDistance(500))];

        Assert.Throws<ArgumentOutOfRangeException>(() => Pm5WorkoutProgram.VariableIntervals(intervals));
    }

    private static int CountCommands(List<byte> commands, byte command)
    {
        int count = 0;
        for (int index = 0; index < commands.Count; index += 2 + commands[index + 1])
        {
            count += commands[index] == command ? 1 : 0;
        }

        return count;
    }
}
