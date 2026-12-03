namespace ErgApp.Domain.Workouts;

/// <summary>How a segment's target power is set: watts written down, or a share of the athlete's own FTP.</summary>
public enum PowerTargetKind
{
    /// <summary>Watts written down: the same for whoever does it (200 W).</summary>
    Fixed = 1,

    /// <summary>A share of the athlete's FTP on that machine (75 %): each one gets their own watts.</summary>
    FromFtp = 2,
}

/// <summary>
/// The power to hold on a machine segment, in watts as the monitor shows them, with a margin either side as a share of
/// the target. Like a target pace, only a guide: it is shown live and in the summary, and never changes a ranking.
/// A segment aims at a pace or at a power, never both.
/// </summary>
public sealed record PowerTarget
{
    public const int DefaultMarginPercent = 5;
    public const int SmallestMarginPercent = 1;
    public const int LargestMarginPercent = 20;
    public const int LowestWatts = 20;
    public const int HighestWatts = 2000;
    public const int LowestFtpPercent = 30;
    public const int HighestFtpPercent = 200;

    private PowerTarget(PowerTargetKind kind, int value, int marginPercent)
    {
        if (marginPercent is < SmallestMarginPercent or > LargestMarginPercent)
        {
            throw new ArgumentOutOfRangeException(nameof(marginPercent), marginPercent, "A power margin goes from 1 to 20 % of the target.");
        }

        Kind = kind;
        Value = value;
        MarginPercent = marginPercent;
    }

    public PowerTargetKind Kind { get; }

    /// <summary>The watts themselves (<see cref="PowerTargetKind.Fixed"/>) or the percentage of the athlete's FTP.</summary>
    public int Value { get; }

    /// <summary>How far from the target still counts as on target, either side, as a percentage of it.</summary>
    public int MarginPercent { get; }

    /// <summary>Watts written down, from 20 to 2000.</summary>
    public static PowerTarget Fixed(int watts, int? marginPercent = null)
    {
        if (watts is < LowestWatts or > HighestWatts)
        {
            throw new ArgumentOutOfRangeException(nameof(watts), watts, "A target power goes from 20 to 2000 W.");
        }

        return new PowerTarget(PowerTargetKind.Fixed, watts, marginPercent ?? DefaultMarginPercent);
    }

    /// <summary>A share of the athlete's FTP, from 30 to 200 %.</summary>
    public static PowerTarget FromFtp(int percent, int? marginPercent = null)
    {
        if (percent is < LowestFtpPercent or > HighestFtpPercent)
        {
            throw new ArgumentOutOfRangeException(nameof(percent), percent, "A share of the FTP goes from 30 to 200 %.");
        }

        return new PowerTarget(PowerTargetKind.FromFtp, percent, marginPercent ?? DefaultMarginPercent);
    }

    /// <summary>The power to hold for this athlete; none when it depends on an FTP they have not given.</summary>
    public PowerBand? BandFor(int? ftp)
    {
        if (Kind == PowerTargetKind.Fixed)
        {
            return new PowerBand(Value, MarginPercent);
        }

        if (ftp is not int watts || watts <= 0)
        {
            return null;
        }

        int target = (int)Math.Round(watts * Value / 100.0, MidpointRounding.AwayFromZero);
        return new PowerBand(Math.Clamp(target, LowestWatts, HighestWatts), MarginPercent);
    }
}

/// <summary>A target power worked out for one athlete, with its margin either side as a percentage of it.</summary>
public sealed record PowerBand(int Target, int MarginPercent)
{
    public int Lowest => (int)Math.Round(Target * (100 - MarginPercent) / 100.0, MidpointRounding.AwayFromZero);

    public int Highest => (int)Math.Round(Target * (100 + MarginPercent) / 100.0, MidpointRounding.AwayFromZero);

    /// <summary>Fewer watts is slower.</summary>
    public PaceVerdict Judge(int watts)
        => watts < Lowest ? PaceVerdict.Slow
            : watts > Highest ? PaceVerdict.Fast
            : PaceVerdict.OnPace;
}
