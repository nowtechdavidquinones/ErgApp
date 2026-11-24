namespace ErgApp.Domain.Workouts;

public sealed record CaloriesTarget : SegmentTarget
{
    public CaloriesTarget(int calories)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(calories);
        Calories = calories;
    }

    public int Calories { get; }
}
