using ErgApp.Concept2.Csafe;
using ErgApp.Domain.Workouts;

namespace ErgApp.Infrastructure.Bluetooth;

internal static class Pm5SegmentProgram
{
    public static byte[] For(SegmentTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);

        return target switch
        {
            DistanceTarget distance => Pm5WorkoutProgram.FixedDistance(distance.Distance.Meters, distance.Distance.Meters),
            TimeTarget time => Pm5WorkoutProgram.FixedTime(time.Duration, time.Duration),
            CaloriesTarget calories => Pm5WorkoutProgram.FixedCalories(calories.Calories, calories.Calories),
            _ => throw new NotSupportedException($"The PM5 cannot be programmed with a {target.GetType().Name}."),
        };
    }
}
