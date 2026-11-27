using System.Buffers.Binary;

namespace ErgApp.Concept2.Csafe;

public static class Pm5WorkoutProgram
{
    private const byte SetPmConfigurationCommand = 0x76;
    private const byte SetDateTimeCommand = 0x22;
    private const byte SetWorkoutTypeCommand = 0x01;
    private const byte SetWorkoutDurationCommand = 0x03;
    private const byte SetSplitDurationCommand = 0x05;
    private const byte SetRestDurationCommand = 0x04;
    private const byte SetScreenStateCommand = 0x13;
    private const byte ConfigureWorkoutCommand = 0x14;
    private const byte SetIntervalTypeCommand = 0x17;
    private const byte SetWorkoutIntervalCountCommand = 0x18;

    private const byte FixedDistanceWithSplits = 3;
    private const byte FixedTimeWithSplits = 5;
    private const byte FixedCaloriesWithSplits = 10;
    private const byte VariableInterval = 8;
    private const int MaximumIntervals = 50;
    private const byte TimeDuration = 0x00;
    private const byte CaloriesDuration = 0x40;
    private const byte DistanceDuration = 0x80;
    private const byte ProgrammingModeEnabled = 1;
    private const byte WorkoutScreen = 1;
    private const byte PrepareToRowWorkout = 1;
    private const byte TerminateWorkoutScreen = 2;
    private const byte GoToMainScreen = 6;

    public static byte[] FixedDistance(int meters, int splitMeters)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(meters);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(splitMeters);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(splitMeters, meters);

        return Build(FixedDistanceWithSplits, DistanceDuration, (uint)meters, (uint)splitMeters);
    }

    public static byte[] FixedTime(TimeSpan duration, TimeSpan split)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(duration, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(split, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(split, duration);

        return Build(FixedTimeWithSplits, TimeDuration, ToHundredthsOfSecond(duration), ToHundredthsOfSecond(split));
    }

    public static byte[] FixedCalories(int calories, int splitCalories)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(calories);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(splitCalories);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(splitCalories, calories);

        return Build(FixedCaloriesWithSplits, CaloriesDuration, (uint)calories, (uint)splitCalories);
    }

    /// <summary>
    /// A variable interval workout, as in the specification's «Variable Interval» example: each interval sets its count, type,
    /// duration and rest and is configured, and the workout screen comes last. A rest of zero chains the intervals with no stop.
    /// The commands are packed into as few frames as the 120-byte limit allows, never splitting a command.
    /// </summary>
    public static IReadOnlyList<byte[]> VariableIntervals(IReadOnlyList<Pm5Interval> intervals)
    {
        ArgumentNullException.ThrowIfNull(intervals);
        if (intervals.Count is 0 or > MaximumIntervals)
        {
            throw new ArgumentOutOfRangeException(nameof(intervals), intervals.Count, $"A PM5 takes from 1 to {MaximumIntervals} intervals.");
        }

        List<byte[]> commands = [];
        for (int index = 0; index < intervals.Count; index++)
        {
            Pm5Interval interval = intervals[index];
            commands.Add([SetWorkoutIntervalCountCommand, 1, (byte)index]);
            if (index == 0)
            {
                commands.Add([SetWorkoutTypeCommand, 1, VariableInterval]);
            }

            commands.Add([SetIntervalTypeCommand, 1, (byte)interval.Kind]);
            commands.Add(DurationCommand(SetWorkoutDurationCommand, DurationTypeOf(interval.Kind), interval.Duration));
            ushort restSeconds = (ushort)interval.Rest.TotalSeconds;
            commands.Add([SetRestDurationCommand, 2, (byte)(restSeconds >> 8), (byte)restSeconds]);
            commands.Add([ConfigureWorkoutCommand, 1, ProgrammingModeEnabled]);
        }

        commands.Add([SetScreenStateCommand, 2, WorkoutScreen, PrepareToRowWorkout]);
        return PackIntoFrames(commands);
    }

    /// <summary>CSAFE_PM_SET_DATETIME (0x22): sets the monitor clock so its logbook and summaries carry the right date.</summary>
    public static byte[] SetDateTime(DateTime localTime)
    {
        int hour = localTime.Hour % 12 == 0 ? 12 : localTime.Hour % 12;
        byte meridiem = localTime.Hour < 12 ? (byte)0 : (byte)1;
        return CsafeFrame.Build(
        [
            SetPmConfigurationCommand, 9,
            SetDateTimeCommand, 7, (byte)hour, (byte)localTime.Minute, meridiem, (byte)localTime.Month, (byte)localTime.Day, (byte)(localTime.Year >> 8), (byte)localTime.Year,
        ]);
    }

    /// <summary>SCREENVALUEWORKOUT_GOTOMAINSCREEN (6): back to the monitor's main menu.</summary>
    public static byte[] MainScreen()
    {
        return CsafeFrame.Build([SetPmConfigurationCommand, 4, SetScreenStateCommand, 2, WorkoutScreen, GoToMainScreen]);
    }

    public static byte[] Terminate()
    {
        return CsafeFrame.Build([SetPmConfigurationCommand, 4, SetScreenStateCommand, 2, WorkoutScreen, TerminateWorkoutScreen]);
    }

    private static byte[] Build(byte workoutType, byte durationType, uint duration, uint split)
    {
        List<byte> commands =
        [
            SetWorkoutTypeCommand, 1, workoutType,
            .. DurationCommand(SetWorkoutDurationCommand, durationType, duration),
            .. DurationCommand(SetSplitDurationCommand, durationType, split),
            ConfigureWorkoutCommand, 1, ProgrammingModeEnabled,
            SetScreenStateCommand, 2, WorkoutScreen, PrepareToRowWorkout,
        ];

        return CsafeFrame.Build([SetPmConfigurationCommand, (byte)commands.Count, .. commands]);
    }

    private static byte DurationTypeOf(Pm5IntervalKind kind) => kind switch
    {
        Pm5IntervalKind.Time => TimeDuration,
        Pm5IntervalKind.Distance => DistanceDuration,
        Pm5IntervalKind.Calories => CaloriesDuration,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown interval type."),
    };

    private static List<byte[]> PackIntoFrames(List<byte[]> commands)
    {
        List<byte[]> frames = [];
        List<byte> wrapped = [];
        foreach (byte[] command in commands)
        {
            if (wrapped.Count > 0 && !CsafeFrame.Fits(Wrap([.. wrapped, .. command])))
            {
                frames.Add(CsafeFrame.Build(Wrap(wrapped)));
                wrapped.Clear();
            }

            wrapped.AddRange(command);
        }

        frames.Add(CsafeFrame.Build(Wrap(wrapped)));
        return frames;
    }

    private static byte[] Wrap(List<byte> commands) => [SetPmConfigurationCommand, (byte)commands.Count, .. commands];

    private static byte[] DurationCommand(byte command, byte durationType, uint value)
    {
        byte[] bytes = [command, 5, durationType, 0, 0, 0, 0];
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(3), value);
        return bytes;
    }

    private static uint ToHundredthsOfSecond(TimeSpan time)
    {
        return checked((uint)Math.Round(time.TotalMilliseconds / 10, MidpointRounding.AwayFromZero));
    }
}
