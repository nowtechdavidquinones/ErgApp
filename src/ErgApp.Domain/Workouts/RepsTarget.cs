namespace ErgApp.Domain.Workouts;

/// <summary>A number of repetitions (15 burpees, 10 snatches): only for a station off the machines, which the athlete closes.</summary>
public sealed record RepsTarget : SegmentTarget
{
    public const int Maximum = 9_999;

    public RepsTarget(int repetitions)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(repetitions, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(repetitions, Maximum);
        Repetitions = repetitions;
    }

    public int Repetitions { get; }
}
