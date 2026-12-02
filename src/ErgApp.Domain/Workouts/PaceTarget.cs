namespace ErgApp.Domain.Workouts;

/// <summary>How a segment's target pace is set: a pace written down, or the athlete's own 2000 m pace plus or minus some seconds.</summary>
public enum PaceTargetKind
{
    /// <summary>A pace written down: the same for whoever does it (1:55.0 per 500 m, 2:10 per 1000 m on the bike).</summary>
    Fixed = 1,

    /// <summary>The athlete's best 2000 m on that machine, as a pace, plus or minus some seconds: each one gets their own.</summary>
    FromBest2K = 2,
}

/// <summary>
/// The pace to hold on a machine segment, per the machine's pace distance (500 m, or 1000 m on the bike), with a margin
/// either side. Only a guide: it is shown live and in the summary, and never changes a ranking.
/// </summary>
public sealed record PaceTarget
{
    public static readonly TimeSpan DefaultMargin = TimeSpan.FromSeconds(2);
    public static readonly TimeSpan SmallestMargin = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan LargestMargin = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan FastestPace = TimeSpan.FromSeconds(50);
    public static readonly TimeSpan SlowestPace = TimeSpan.FromMinutes(10) - TimeSpan.FromSeconds(1);
    public static readonly TimeSpan LargestOffset = TimeSpan.FromSeconds(60);

    private PaceTarget(PaceTargetKind kind, TimeSpan value, TimeSpan margin)
    {
        if (margin < SmallestMargin || margin > LargestMargin || margin.Ticks % TimeSpan.TicksPerSecond != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(margin), margin, "A pace margin goes from 1 to 10 whole seconds.");
        }

        Kind = kind;
        Value = value;
        Margin = margin;
    }

    public PaceTargetKind Kind { get; }

    /// <summary>The pace itself (<see cref="PaceTargetKind.Fixed"/>) or the seconds added to the 2000 m pace, negative to go faster.</summary>
    public TimeSpan Value { get; }

    /// <summary>How far from the target still counts as on pace, either side.</summary>
    public TimeSpan Margin { get; }

    /// <summary>A pace written down, to the tenth of a second, from 0:50 to 9:59.</summary>
    public static PaceTarget Fixed(TimeSpan pace, TimeSpan? margin = null)
    {
        TimeSpan tenths = TimeSpan.FromTicks(pace.Ticks / (TimeSpan.TicksPerSecond / 10) * (TimeSpan.TicksPerSecond / 10));
        if (tenths < FastestPace || tenths > SlowestPace)
        {
            throw new ArgumentOutOfRangeException(nameof(pace), pace, "A target pace goes from 0:50 to 9:59.");
        }

        return new PaceTarget(PaceTargetKind.Fixed, tenths, margin ?? DefaultMargin);
    }

    /// <summary>The athlete's best 2000 m pace plus or minus whole seconds, up to a minute either way.</summary>
    public static PaceTarget FromBest2K(TimeSpan offset, TimeSpan? margin = null)
    {
        if (offset.Duration() > LargestOffset || offset.Ticks % TimeSpan.TicksPerSecond != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(offset), offset, "The seconds added to the 2000 m pace go from -60 to +60, whole.");
        }

        return new PaceTarget(PaceTargetKind.FromBest2K, offset, margin ?? DefaultMargin);
    }

    /// <summary>The pace to hold for this athlete; none when it depends on a 2000 m they have never done.</summary>
    public PaceBand? BandFor(TimeSpan? best2KPace)
    {
        if (Kind == PaceTargetKind.Fixed)
        {
            return new PaceBand(Value, Margin);
        }

        if (best2KPace is not TimeSpan best || best <= TimeSpan.Zero)
        {
            return null;
        }

        TimeSpan pace = best + Value;
        return new PaceBand(pace < FastestPace ? FastestPace : pace > SlowestPace ? SlowestPace : pace, Margin);
    }
}

/// <summary>Where a pace stands against the target: within the margin, slower or faster.</summary>
public enum PaceVerdict
{
    OnPace,
    Slow,
    Fast,
}

/// <summary>A target pace worked out for one athlete, with its margin either side.</summary>
public sealed record PaceBand(TimeSpan Target, TimeSpan Margin)
{
    /// <summary>A pace is a time per distance: more time is slower.</summary>
    public PaceVerdict Judge(TimeSpan pace)
        => pace > Target + Margin ? PaceVerdict.Slow
            : pace < Target - Margin ? PaceVerdict.Fast
            : PaceVerdict.OnPace;
}
