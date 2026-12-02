namespace ErgApp.Domain.Workouts;

/// <summary>
/// A station off the machines: its name as the athlete reads it and, when it is one of the <see cref="Movements"/>,
/// its code. Run and the catalogue's movements have a code; anything written by hand only has its name.
/// </summary>
public sealed record ManualActivity : SegmentActivity
{
    public const int MaximumNameLength = 40;

    public ManualActivity(string name, string? movement = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (movement is not null && Movements.Find(movement) is null)
        {
            throw new ArgumentException($"Unknown movement «{movement}».", nameof(movement));
        }

        Name = name.Trim();
        Movement = movement;
    }

    public string Name { get; }

    /// <summary>The catalogue's code, or empty for a movement written by hand.</summary>
    public string? Movement { get; }
}
