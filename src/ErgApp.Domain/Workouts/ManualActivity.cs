namespace ErgApp.Domain.Workouts;

public sealed record ManualActivity : SegmentActivity
{
    public ManualActivity(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name.Trim();
    }

    public string Name { get; }
}
